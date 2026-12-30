using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Collection.HarvestForecasts;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.PriceBoard;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class HarvestForecastTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234567";
    private const string Ip = "198.51.100.1";

    private readonly IHarvestForecastAppService _appService;
    private readonly IFarmerPortalAppService _portal;
    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly ICurrentTenant _currentTenant;

    public HarvestForecastTests()
    {
        _appService = GetRequiredService<IHarvestForecastAppService>();
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _gardenRepository = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _orderRepository = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private record Setup(Guid TenantId, Guid FarmerId, Guid ProductId, string Secret);

    private static DateOnly TodayVn() => PriceBoardManager.ToVnDate(DateTime.UtcNow);

    /// <summary>Thứ Hai đầu tiên cách hôm nay ít nhất 14 ngày.</summary>
    private static DateOnly FutureMonday()
    {
        var d = TodayVn().AddDays(14);
        while (d.DayOfWeek != DayOfWeek.Monday)
            d = d.AddDays(1);
        return d;
    }

    private static CreateFarmerHarvestForecastInput PortalInput(Guid productId, DateOnly from, DateOnly to,
        decimal? kg = 100, Guid? gardenId = null)
        => new()
        {
            ProductId = productId,
            GardenId = gardenId,
            ExpectedFrom = from,
            ExpectedTo = to,
            EstimatedKg = kg
        };

    private static CreateHarvestForecastDto StaffInput(Guid farmerId, Guid productId, DateOnly from, DateOnly to,
        decimal? kg = 100)
        => new()
        {
            FarmerId = farmerId,
            ProductId = productId,
            ExpectedFrom = from,
            ExpectedTo = to,
            EstimatedKg = kg
        };

    [Fact]
    public async Task Create_Validates_Dates_And_Kg()
    {
        var s = await SetupAsync("V");
        using (_currentTenant.Change(s.TenantId))
        {
            var today = TodayVn();

            // From > To
            (await Should.ThrowAsync<BusinessException>(() => Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(10), today.AddDays(9)))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastDatesInvalid);

            // Khoảng > 60 ngày
            (await Should.ThrowAsync<BusinessException>(() => Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(10), today.AddDays(71)))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastSpanTooLong);

            // From trước hôm nay quá 7 ngày
            (await Should.ThrowAsync<BusinessException>(() => Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(-8), today.AddDays(-7)))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastDateOutOfRange);

            // To quá hôm nay + 365 ngày
            (await Should.ThrowAsync<BusinessException>(() => Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(366), today.AddDays(367)))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastDateOutOfRange);

            // Kg <= 0 và > 1.000.000
            (await Should.ThrowAsync<BusinessException>(() => Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(5), today.AddDays(6), 0))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastKgInvalid);
            (await Should.ThrowAsync<BusinessException>(() => Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(5), today.AddDays(6), 1_000_001m))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastKgInvalid);

            // Biên hợp lệ: From = hôm nay - 7, To = From + 60, kg = 1.000.000
            var ok = await Staff(StaffInput(s.FarmerId, s.ProductId, today.AddDays(-7), today.AddDays(53), 1_000_000m));
            ok.Source.ShouldBe(HarvestForecastSource.Staff);
            ok.Status.ShouldBe(HarvestForecastStatus.Active);
        }
    }

    [Fact]
    public async Task Portal_Create_With_Other_Farmers_Garden_Returns_NotFound()
    {
        var s = await SetupAsync("G");
        using (_currentTenant.Change(s.TenantId))
        {
            var otherFarmerId = await CreateFarmerAsync("G2");
            var otherGarden = await CreateGardenAsync(otherFarmerId);
            var ownGarden = await CreateGardenAsync(s.FarmerId);
            var from = TodayVn().AddDays(10);

            var denied = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(s.ProductId, from, from.AddDays(3), 50, otherGarden), Ip, "test"));
            denied.Status.ShouldBe(FarmerLinkAccessResult.NotFound);

            var ok = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(s.ProductId, from, from.AddDays(3), 50, ownGarden), Ip, "test"));
            ok.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            ok.Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            var list = await WithUnitOfWorkAsync(() => _appService.GetListAsync(new GetHarvestForecastListInput { FarmerId = s.FarmerId }));
            list.TotalCount.ShouldBe(1);
            list.Items[0].Source.ShouldBe(HarvestForecastSource.Portal);
            list.Items[0].GardenId.ShouldBe(ownGarden);
        }
    }

    [Fact]
    public async Task Portal_Create_Rejects_Invalid_Input_Without_Saving()
    {
        var s = await SetupAsync("I");
        using (_currentTenant.Change(s.TenantId))
        {
            var from = TodayVn().AddDays(10);

            var badKg = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(s.ProductId, from, from.AddDays(2), -5), Ip, "test"));
            badKg.Outcome.ShouldBe(FarmerPortalOutcome.InvalidInput);

            var unknownProduct = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(Guid.NewGuid(), from, from.AddDays(2)), Ip, "test"));
            unknownProduct.Outcome.ShouldBe(FarmerPortalOutcome.InvalidInput);

            var list = await WithUnitOfWorkAsync(() => _appService.GetListAsync(new GetHarvestForecastListInput { FarmerId = s.FarmerId }));
            list.TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Portal_Cancel_Twice_Returns_AlreadyExisted_And_Other_Farmers_Forecast_Is_NotFound()
    {
        var s = await SetupAsync("C");
        using (_currentTenant.Change(s.TenantId))
        {
            var from = TodayVn().AddDays(10);
            await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(s.ProductId, from, from.AddDays(2)), Ip, "test"));
            var id = (await WithUnitOfWorkAsync(() => _appService.GetListAsync(new GetHarvestForecastListInput { FarmerId = s.FarmerId }))).Items[0].Id;

            var first = await WithUnitOfWorkAsync(() => _portal.CancelHarvestForecastAsync(s.Secret, id, Ip, "test"));
            first.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            first.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
            first.AlreadyExisted.ShouldBeFalse();

            var second = await WithUnitOfWorkAsync(() => _portal.CancelHarvestForecastAsync(s.Secret, id, Ip, "test"));
            second.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            second.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
            second.AlreadyExisted.ShouldBeTrue();

            // Dự báo của nông dân khác (tạo bởi nhân viên) → NotFound khi gọi bằng link của nông dân này.
            var otherFarmerId = await CreateFarmerAsync("C2");
            var other = await Staff(StaffInput(otherFarmerId, s.ProductId, from, from.AddDays(2)));
            var denied = await WithUnitOfWorkAsync(() => _portal.CancelHarvestForecastAsync(s.Secret, other.Id, Ip, "test"));
            denied.Status.ShouldBe(FarmerLinkAccessResult.NotFound);

            var stillActive = await WithUnitOfWorkAsync(() => _appService.GetListAsync(
                new GetHarvestForecastListInput { FarmerId = otherFarmerId, Status = HarvestForecastStatus.Active }));
            stillActive.TotalCount.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Portal_Limits_Active_Forecasts_To_20()
    {
        var s = await SetupAsync("L");
        using (_currentTenant.Change(s.TenantId))
        {
            var from = TodayVn().AddDays(10);
            for (var i = 0; i < 20; i++)
            {
                var r = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                    s.Secret, PortalInput(s.ProductId, from.AddDays(i), from.AddDays(i + 1)), Ip, "test"));
                r.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
            }

            var over = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(s.ProductId, from, from.AddDays(1)), Ip, "test"));
            over.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            over.Outcome.ShouldBe(FarmerPortalOutcome.TooManyForecasts);

            // Huỷ 1 cái thì tạo lại được.
            var first = (await WithUnitOfWorkAsync(() => _appService.GetListAsync(new GetHarvestForecastListInput { FarmerId = s.FarmerId }))).Items[0];
            await WithUnitOfWorkAsync(() => _appService.CancelAsync(first.Id));
            var again = await WithUnitOfWorkAsync(() => _portal.CreateHarvestForecastAsync(
                s.Secret, PortalInput(s.ProductId, from, from.AddDays(1)), Ip, "test"));
            again.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        }
    }

    [Fact]
    public async Task Calendar_Groups_By_Monday_Week_And_Ignores_Null_Kg()
    {
        var s = await SetupAsync("W");
        using (_currentTenant.Change(s.TenantId))
        {
            var monday = FutureMonday();
            var sunday = monday.AddDays(-1);
            var otherFarmerId = await CreateFarmerAsync("W2");

            await Staff(StaffInput(s.FarmerId, s.ProductId, sunday, sunday.AddDays(3), 100));       // tuần trước
            await Staff(StaffInput(s.FarmerId, s.ProductId, monday, monday.AddDays(3), 200));       // tuần của monday
            await Staff(StaffInput(otherFarmerId, s.ProductId, monday.AddDays(6), monday.AddDays(9), null)); // Chủ nhật, cùng tuần
            await Staff(StaffInput(s.FarmerId, s.ProductId, monday.AddDays(2), monday.AddDays(4), 50));       // cùng tuần, cùng nông dân
            var cancelled = await Staff(StaffInput(s.FarmerId, s.ProductId, monday, monday.AddDays(1), 9999));
            await WithUnitOfWorkAsync(() => _appService.CancelAsync(cancelled.Id));

            var calendar = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = sunday.AddDays(-7), To = monday.AddDays(30) }));

            calendar.Rows.Count.ShouldBe(2);

            var prev = calendar.Rows.Single(x => x.WeekStart == monday.AddDays(-7));
            prev.ProductId.ShouldBe(s.ProductId);
            prev.ForecastCount.ShouldBe(1);
            prev.FarmerCount.ShouldBe(1);
            prev.TotalEstimatedKg.ShouldBe(100m);

            var week = calendar.Rows.Single(x => x.WeekStart == monday);
            week.ForecastCount.ShouldBe(3);
            week.FarmerCount.ShouldBe(2);
            week.TotalEstimatedKg.ShouldBe(250m); // 200 + 50, dòng null không cộng, dòng đã huỷ không tính
            week.ProductName.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public async Task Calendar_Rejects_Range_Over_180_Days_And_Filters_By_Product()
    {
        var s = await SetupAsync("R");
        using (_currentTenant.Change(s.TenantId))
        {
            var from = TodayVn();
            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = from, To = from.AddDays(181) })));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastCalendarRangeInvalid);

            var ex2 = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = from.AddDays(5), To = from })));
            ex2.Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastCalendarRangeInvalid);

            var otherProduct = await CreateProductAsync("R2");
            await Staff(StaffInput(s.FarmerId, s.ProductId, from.AddDays(10), from.AddDays(12)));
            await Staff(StaffInput(s.FarmerId, otherProduct, from.AddDays(10), from.AddDays(12)));

            var all = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = from, To = from.AddDays(180) }));
            all.Rows.Count.ShouldBe(2);

            var one = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = from, To = from.AddDays(180), ProductId = otherProduct }));
            one.Rows.Count.ShouldBe(1);
            one.Rows[0].ProductId.ShouldBe(otherProduct);

            // Đúng 180 ngày thì được.
            (await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = from, To = from.AddDays(180) }))).ShouldNotBeNull();
        }
    }

    [Fact]
    public async Task Calendar_Splits_By_Province_And_Filters_By_ProvinceCode()
    {
        var s = await SetupAsync("PV");
        using (_currentTenant.Change(s.TenantId))
        {
            var monday = FutureMonday();
            var farmerA = await CreateFarmerAsync("PVA", "01");
            var farmerB = await CreateFarmerAsync("PVB", "79");
            await Staff(StaffInput(farmerA, s.ProductId, monday, monday.AddDays(2), 100));
            await Staff(StaffInput(farmerB, s.ProductId, monday.AddDays(1), monday.AddDays(3), 40));

            var input = new GetHarvestCalendarInput { From = monday, To = monday.AddDays(6) };
            var all = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(input));
            all.Rows.Count.ShouldBe(2);
            all.Rows.Select(x => x.RegionCode).OrderBy(x => x).ToArray().ShouldBe(new[] { "01", "79" });
            all.Rows.Single(x => x.RegionCode == "01").TotalEstimatedKg.ShouldBe(100m);
            all.Rows.Single(x => x.RegionCode == "79").TotalEstimatedKg.ShouldBe(40m);

            var one = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = monday, To = monday.AddDays(6), ProvinceCode = "79" }));
            one.Rows.Count.ShouldBe(1);
            one.Rows[0].RegionCode.ShouldBe("79");
            one.Rows[0].FarmerCount.ShouldBe(1);

            typeof(HarvestCalendarRowDto).GetProperties().Select(x => x.Name).ShouldNotContain("DistrictCode");
        }
    }

    [Fact]
    public async Task Calendar_Farmer_Without_ProvinceCode_Has_Null_Region_Is_Counted_And_Excluded_By_Province_Filter()
    {
        var s = await SetupAsync("NP");
        using (_currentTenant.Change(s.TenantId))
        {
            var monday = FutureMonday();
            var noProvince = await CreateFarmerAsync("NPA"); // ProvinceCode = null
            var withProvince = await CreateFarmerAsync("NPB", "79");
            await Staff(StaffInput(noProvince, s.ProductId, monday, monday.AddDays(2), 70));
            await Staff(StaffInput(withProvince, s.ProductId, monday.AddDays(1), monday.AddDays(3), 30));

            var all = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = monday, To = monday.AddDays(6) }));
            all.Rows.Count.ShouldBe(2);

            var nullRow = all.Rows.Single(x => x.RegionCode == null);
            nullRow.ForecastCount.ShouldBe(1);
            nullRow.FarmerCount.ShouldBe(1);
            nullRow.TotalEstimatedKg.ShouldBe(70m);
            all.Rows.Single(x => x.RegionCode == "79").TotalEstimatedKg.ShouldBe(30m);

            var filtered = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = monday, To = monday.AddDays(6), ProvinceCode = "79" }));
            filtered.Rows.Count.ShouldBe(1);
            filtered.Rows[0].RegionCode.ShouldBe("79");
            filtered.Rows.ShouldNotContain(x => x.RegionCode == null);

            // Tỉnh không có dự báo nào: không lấy dòng không rõ tỉnh.
            var none = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = monday, To = monday.AddDays(6), ProvinceCode = "01" }));
            none.Rows.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Calendar_Does_Not_Leak_Farmer_Pii()
    {
        var s = await SetupAsync("P");
        using (_currentTenant.Change(s.TenantId))
        {
            var from = TodayVn().AddDays(10);
            await Staff(StaffInput(s.FarmerId, s.ProductId, from, from.AddDays(2)));

            var calendar = await WithUnitOfWorkAsync(() => _appService.GetCalendarAsync(
                new GetHarvestCalendarInput { From = TodayVn(), To = TodayVn().AddDays(60) }));
            calendar.Rows.ShouldNotBeEmpty();

            var json = JsonSerializer.Serialize(calendar);
            json.ShouldNotContain(Phone);
            json.ShouldNotContain("Nong dan P");
            json.ShouldNotContain(s.FarmerId.ToString());
            json.ToLowerInvariant().ShouldNotContain("phone");

            var props = typeof(HarvestCalendarRowDto).GetProperties().Select(x => x.Name).ToList();
            props.ShouldNotContain("FarmerId");
            props.ShouldNotContain("FarmerName");
            props.ShouldNotContain("Phone");
        }
    }

    [Fact]
    public async Task GetList_Filters_By_Overlapping_Date_Range()
    {
        var s = await SetupAsync("O");
        using (_currentTenant.Change(s.TenantId))
        {
            var d = TodayVn();
            var a = await Staff(StaffInput(s.FarmerId, s.ProductId, d.AddDays(10), d.AddDays(15)));
            var b = await Staff(StaffInput(s.FarmerId, s.ProductId, d.AddDays(20), d.AddDays(25)));

            async Task<Guid[]> Ids(DateOnly? from, DateOnly? to)
            {
                var r = await WithUnitOfWorkAsync(() => _appService.GetListAsync(
                    new GetHarvestForecastListInput { From = from, To = to, MaxResultCount = 50 }));
                return r.Items.Select(x => x.Id).OrderBy(x => x).ToArray();
            }

            // Chạm biên 2 đầu: cả hai giao.
            (await Ids(d.AddDays(15), d.AddDays(20))).ShouldBe(new[] { a.Id, b.Id }.OrderBy(x => x).ToArray());
            // Khoảng nằm giữa 2 dự báo: không giao.
            (await Ids(d.AddDays(16), d.AddDays(19))).ShouldBeEmpty();
            // Chỉ giao dự báo a (chạm ExpectedFrom).
            (await Ids(d.AddDays(5), d.AddDays(10))).ShouldBe(new[] { a.Id });
            // Chỉ giao dự báo b (chạm ExpectedTo).
            (await Ids(d.AddDays(25), d.AddDays(30))).ShouldBe(new[] { b.Id });
            // Chỉ có From / chỉ có To.
            (await Ids(d.AddDays(21), null)).ShouldBe(new[] { b.Id });
            (await Ids(null, d.AddDays(14))).ShouldBe(new[] { a.Id });
        }
    }

    [Fact]
    public async Task Staff_Update_MarkHarvested_And_Cancel_Follow_Status_Rules()
    {
        var s = await SetupAsync("S");
        using (_currentTenant.Change(s.TenantId))
        {
            var d = TodayVn();
            var created = await Staff(StaffInput(s.FarmerId, s.ProductId, d.AddDays(10), d.AddDays(12)));

            var updated = await WithUnitOfWorkAsync(() => _appService.UpdateAsync(created.Id, new UpdateHarvestForecastDto
            {
                ExpectedFrom = d.AddDays(11),
                ExpectedTo = d.AddDays(14),
                EstimatedKg = 300,
                Note = "doi lich"
            }));
            updated.ExpectedFrom.ShouldBe(d.AddDays(11));
            updated.EstimatedKg.ShouldBe(300m);

            var harvested = await WithUnitOfWorkAsync(() => _appService.MarkHarvestedAsync(created.Id));
            harvested.Status.ShouldBe(HarvestForecastStatus.Harvested);

            // Đã thu hoạch thì không huỷ / đánh dấu lại được.
            (await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _appService.CancelAsync(created.Id))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastInvalidTransition);
            (await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _appService.MarkHarvestedAsync(created.Id))))
                .Code.ShouldBe(ArilyDomainErrorCodes.HarvestForecastInvalidTransition);
        }
    }

    private async Task<Guid> InsertProductAsync(string name)
    {
        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "HF-" + Guid.NewGuid().ToString("N")[..10], name);
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));
        return product.Id;
    }

    private async Task InsertOrderAsync(Guid farmerId, Guid productId, DateTime purchaseDate, PurchaseOrderStatus status)
    {
        var order = new PurchaseOrder(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), farmerId, productId,
            "PO-" + Guid.NewGuid().ToString("N")[..10], purchaseDate);
        if (status == PurchaseOrderStatus.Confirmed || status == PurchaseOrderStatus.Completed)
            order.Confirm();
        if (status == PurchaseOrderStatus.Completed)
            order.Complete();
        if (status == PurchaseOrderStatus.Cancelled)
            order.Cancel("test");
        await WithUnitOfWorkAsync(() => _orderRepository.InsertAsync(order));
    }

    [Fact]
    public async Task Portal_Product_Options_Put_Recently_Sold_First_Then_Active_By_Name()
    {
        var s = await SetupAsync("PO1");
        using (_currentTenant.Change(s.TenantId))
        {
            var apple = await InsertProductAsync("Tao");
            var zebra = await InsertProductAsync("Zebra");
            var soldNew = await InsertProductAsync("Sau rieng");
            var soldOld = await InsertProductAsync("Mit");
            var cancelled = await InsertProductAsync("Cam");
            await InsertOrderAsync(s.FarmerId, soldNew, DateTime.UtcNow.AddDays(-10), PurchaseOrderStatus.Completed);
            await InsertOrderAsync(s.FarmerId, zebra, DateTime.UtcNow.AddDays(-300), PurchaseOrderStatus.Confirmed);
            await InsertOrderAsync(s.FarmerId, soldOld, DateTime.UtcNow.AddDays(-400), PurchaseOrderStatus.Completed);
            await InsertOrderAsync(s.FarmerId, cancelled, DateTime.UtcNow.AddDays(-5), PurchaseOrderStatus.Cancelled);

            var view = await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, Ip, "test"));
            var names = view.Model!.ProductOptions.Select(x => x.Name).ToList();

            // Đã bán trong 365 ngày (theo tên): Sau rieng, Zebra. Còn lại theo tên.
            names.Take(2).ShouldBe(new[] { "Sau rieng", "Zebra" });
            names.Skip(2).ToList().ShouldBe(names.Skip(2).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList());
            names.ShouldContain("Mit");
            names.ShouldContain("Cam");
            names.ShouldContain("Tao");
            view.Model.ProductFilterVisible.ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Portal_Product_Options_Cap_At_300_And_Filter_By_Name_Ignoring_Diacritics()
    {
        var s = await SetupAsync("PO2");
        using (_currentTenant.Change(s.TenantId))
        {
            var products = Enumerable.Range(0, 305)
                .Select(i => new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(),
                    "HFB-" + i, "Nong san " + i.ToString("D3")))
                .ToList();
            var special = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "HFB-X", "Sầu riêng Ri6");
            products.Add(special);
            await WithUnitOfWorkAsync(() => _productRepository.InsertManyAsync(products));

            var all = await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, Ip, "test"));
            all.Model!.ProductOptions.Count.ShouldBe(300);
            all.Model.ProductFilterVisible.ShouldBeTrue();

            var filtered = await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, Ip, "test", "SAU RIENG"));
            filtered.Model!.ProductOptions.Select(x => x.Id).ShouldBe(new[] { special.Id });
            filtered.Model.ProductQuery.ShouldBe("SAU RIENG");

            var none = await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, Ip, "test", "khong co"));
            none.Model!.ProductOptions.ShouldBeEmpty();
        }
    }

    private Task<HarvestForecastDto> Staff(CreateHarvestForecastDto input)
        => WithUnitOfWorkAsync(() => _appService.CreateAsync(input));

    private async Task<Guid> CreateFarmerAsync(string suffix, string? provinceCode = null)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-HF-" + suffix, "Nong dan " + suffix, Phone)
        {
            ProvinceCode = provinceCode
        };
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    private async Task<Guid> CreateProductAsync(string code)
    {
        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "HF-" + code, "San pham " + code);
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));
        return product.Id;
    }

    private async Task<Guid> CreateGardenAsync(Guid farmerId)
    {
        var garden = new FarmerGarden(Guid.NewGuid(), _currentTenant.Id, farmerId, Guid.NewGuid(), "Vuon " + Guid.NewGuid().ToString("N")[..6]);
        await WithUnitOfWorkAsync(() => _gardenRepository.InsertAsync(garden));
        return garden.Id;
    }

    private async Task<Setup> SetupAsync(string suffix)
    {
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
            {
                Title = "Chinh sach v1",
                ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
            });
            await _policyAppService.ActivateAsync(policy.Id);

            var farmerId = await CreateFarmerAsync(suffix);
            await _consentAppService.GrantAsync(farmerId, new GrantConsentInput
            {
                Purpose = ConsentPurpose.DebtView,
                Channel = ConsentChannel.WebLink,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });

            var productId = await CreateProductAsync(suffix);
            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmerId, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
            return new Setup(tenantId, farmerId, productId, secret);
        }
    }
}
