using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Crm;
using Arily.Enums;
using Arily.PriceBoard;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class PriceBoardTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPriceBoardAppService _appService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly PriceBoardManager _manager;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IRepository<PriceBoardEntry, Guid> _priceBoardRepository;

    public PriceBoardTests()
    {
        _priceBoardRepository = GetRequiredService<IRepository<PriceBoardEntry, Guid>>();
        _appService = GetRequiredService<IPriceBoardAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _manager = GetRequiredService<PriceBoardManager>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Publish_Twice_With_Same_ClientRequestId_Creates_One_Entry()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P1");
            var request = Guid.NewGuid();

            var first = await PublishAsync(productId, 10_000, request);
            var second = await PublishAsync(productId, 10_000, request);

            second.Id.ShouldBe(first.Id);
            (await _appService.GetVersionsAsync(first.Id)).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Republish_Creates_Version_2_And_Today_Returns_It()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P2");
            var v1 = await PublishAsync(productId, 10_000);
            var v2 = await PublishAsync(productId, 11_000);

            v2.Version.ShouldBe(2);
            v2.SupersedesId.ShouldBe(v1.Id);

            var today = await _appService.GetTodayAsync(productId);
            today.Count.ShouldBe(1);
            today[0].Id.ShouldBe(v2.Id);
            today[0].UnitPricePerKg.ShouldBe(11_000);
            today[0].YesterdayPricePerKg.ShouldBeNull();

            (await _appService.GetVersionsAsync(v2.Id)).Select(x => x.Version).ToArray().ShouldBe(new[] { 1, 2 });
        }
    }

    [Fact]
    public async Task Large_Change_Without_Confirm_Throws_And_With_Confirm_Succeeds()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P3");
            await PublishAsync(productId, 10_000);

            var ex = await Should.ThrowAsync<BusinessException>(() => PublishAsync(productId, 100_000));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceBoardLargeChangeNeedsConfirm);

            var ok = await PublishAsync(productId, 100_000, confirm: true);
            ok.Version.ShouldBe(2);
        }
    }

    [Fact]
    public async Task First_Entry_Of_Day_Is_Compared_With_Previous_Day()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P3b");
            var yesterday = PriceBoardEntry.Create(
                Guid.NewGuid(), _currentTenant.Id, productId, _manager.TodayVn().AddDays(-1),
                PriceBoardEntry.DefaultSessionNo, "", 25_000, null, 1, null, DateTime.UtcNow.AddDays(-1), Guid.NewGuid());
            await WithUnitOfWorkAsync(() => _priceBoardRepository.InsertAsync(yesterday));

            var ex = await Should.ThrowAsync<BusinessException>(() => PublishAsync(productId, 50_000));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceBoardLargeChangeNeedsConfirm);

            var ok = await PublishAsync(productId, 50_000, confirm: true);
            ok.Version.ShouldBe(1);
            ok.SupersedesId.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10_000_001)]
    public async Task Price_Out_Of_Range_Throws(decimal price)
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P4");
            var ex = await Should.ThrowAsync<BusinessException>(() => PublishAsync(productId, price));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceBoardPriceOutOfRange);
        }
    }

    [Fact]
    public async Task Other_Tenant_Cannot_See_Or_Publish()
    {
        Guid productId;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            productId = await CreateProductAsync("P5");
            await PublishAsync(productId, 10_000);
        }

        using (_currentTenant.Change(Guid.NewGuid()))
        {
            (await _appService.GetTodayAsync(productId)).ShouldBeEmpty();
            var ex = await Should.ThrowAsync<BusinessException>(() => PublishAsync(productId, 10_000));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceBoardProductNotFound);
        }
    }

    [Fact]
    public async Task History_Longer_Than_92_Days_Throws_And_92_Days_Is_Allowed()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P6");
            var to = new DateOnly(2026, 12, 31);

            var ex = await Should.ThrowAsync<BusinessException>(
                () => _appService.GetHistoryAsync(productId, to.AddDays(-92), to));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceBoardHistoryRangeTooLong);

            (await _appService.GetHistoryAsync(productId, to.AddDays(-91), to)).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task History_Returns_Last_Version_Of_Each_Day()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P7");
            await PublishAsync(productId, 10_000);
            var last = await PublishAsync(productId, 12_000);

            var today = _manager.TodayVn();
            var history = await _appService.GetHistoryAsync(productId, today.AddDays(-3), today);

            history.Count.ShouldBe(1);
            history[0].Id.ShouldBe(last.Id);
            history[0].Version.ShouldBe(2);
        }
    }

    [Fact]
    public void Vn_Date_2330_Utc_Is_Next_Day()
    {
        PriceBoardManager.ToVnDate(new DateTime(2026, 12, 29, 23, 30, 0, DateTimeKind.Utc))
            .ShouldBe(new DateOnly(2026, 12, 30));
        PriceBoardManager.ToVnDate(new DateTime(2026, 12, 29, 16, 30, 0, DateTimeKind.Utc))
            .ShouldBe(new DateOnly(2026, 12, 29));
    }

    [Fact]
    public async Task Reference_Price_Uses_Vn_Day_Boundary()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P8");
            await PublishAsync(productId, 10_000);
            var day = _manager.TodayVn();
            var utcDay = new DateTime(day.Year, day.Month, day.Day, 0, 0, 0, DateTimeKind.Utc);

            // 16:30 UTC = 23:30 VN cùng ngày; 23:30 UTC = 06:30 VN hôm sau.
            (await WithUnitOfWorkAsync(() => _manager.GetReferencePriceAsync(productId, null, utcDay.AddHours(16.5))))
                .ShouldBe(10_000);
            (await WithUnitOfWorkAsync(() => _manager.GetReferencePriceAsync(productId, null, utcDay.AddHours(23.5))))
                .ShouldBeNull();
        }
    }

    [Fact]
    public async Task Order_More_Than_5_Percent_Below_Posted_Price_Sets_Flag()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var productId = await CreateProductAsync("P9");
            await PublishAsync(productId, 10_000);

            var below = await CreateOrderAsync(productId, "B", 9_400);
            below.BelowPostedPrice.ShouldBe(true);
            below.PostedPricePerKg.ShouldBe(10_000);

            var within = await CreateOrderAsync(productId, "W", 9_600);
            within.BelowPostedPrice.ShouldBe(false);

            var other = await CreateOrderAsync(await CreateProductAsync("P9b"), "N", 1_000);
            other.BelowPostedPrice.ShouldBe(false);
            other.PostedPricePerKg.ShouldBeNull();
        }
    }

    private Task<PriceBoardEntryDto> PublishAsync(Guid productId, decimal price, Guid? request = null, bool confirm = false) =>
        _appService.PublishAsync(new PublishPriceInput
        {
            ProductId = productId,
            UnitPricePerKg = price,
            ClientRequestId = request ?? Guid.NewGuid(),
            ConfirmLargeChange = confirm
        });

    private async Task<Guid> CreateProductAsync(string code)
    {
        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "PB-" + code, "San pham " + code);
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));
        return product.Id;
    }

    private async Task<PurchaseOrderDto> CreateOrderAsync(Guid productId, string suffix, decimal unitPrice)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-PB-" + suffix, "Nong dan " + suffix,
            "09" + Math.Abs(Guid.NewGuid().GetHashCode() % 100000000).ToString("D8"));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), _currentTenant.Id, "S-PB-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        return await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = productId,
            OrderNo = "PO-PB-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = unitPrice
        });
    }
}
