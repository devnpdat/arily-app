using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Enums;
using Arily.Inventory;
using Arily.Sales.SalesOrders;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class SalesOrderAppServiceTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ISalesOrderAppService _service;
    private readonly IRepository<Product, Guid> _products;
    private readonly IRepository<Lot, Guid> _lots;

    public SalesOrderAppServiceTests()
    {
        _service = GetRequiredService<ISalesOrderAppService>();
        _products = GetRequiredService<IRepository<Product, Guid>>();
        _lots = GetRequiredService<IRepository<Lot, Guid>>();
    }

    private async Task<Guid> SeedProductAsync(string code)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _products.InsertAsync(new Product(id, null, Guid.NewGuid(), Guid.NewGuid(), code, "SP " + code), autoSave: true);
        });
        return id;
    }

    private async Task<Guid> SeedLotAsync(string code, Guid productId)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _lots.InsertAsync(
                new Lot(id, null, code, Guid.NewGuid(), Guid.NewGuid(), productId, Guid.NewGuid(), 100m, DateTime.UtcNow),
                autoSave: true);
        });
        return id;
    }

    private static CreateUpdateSalesOrderDto NewInput(string orderNo, params CreateUpdateSalesOrderDetailDto[] lines) => new()
    {
        OrderNo = orderNo,
        CustomerId = ArilyCrmTestDataSeedContributor.CustomerVuaId,
        OrderDate = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc),
        Details = new List<CreateUpdateSalesOrderDetailDto>(lines)
    };

    private static CreateUpdateSalesOrderDetailDto Line(Guid productId, decimal qty, decimal price, decimal? vat, Guid? lotId = null) => new()
    {
        ProductId = productId,
        LotId = lotId,
        QuantityKg = qty,
        UnitPrice = price,
        VatRate = vat
    };

    [Fact]
    public async Task Create_Should_Compute_Totals_On_Server()
    {
        var p = await SeedProductAsync("SP-T1");
        var input = NewInput("SO-T1", Line(p, 10m, 20_000m, 0m), Line(p, 5m, 15_000m, 5m));
        input.DiscountAmount = 5_000m;
        input.PaymentMethod = SalesPaymentMethod.Debt;

        var created = await _service.CreateAsync(input);

        // Chiết khấu phân bổ: 3.636 (dòng 200.000) + 1.364 (dòng 75.000); VAT = (75.000 - 1.364) x 5% = 3.682
        created.TotalAmount.ShouldBe(275_000m);
        created.VatAmount.ShouldBe(3_682m);
        created.DiscountAmount.ShouldBe(5_000m);
        created.NetAmount.ShouldBe(273_682m);
        created.DebtAmount.ShouldBe(273_682m);
        created.PaymentMethod.ShouldBe(SalesPaymentMethod.Debt);

        var loaded = await _service.GetAsync(created.Id);
        loaded.TotalAmount.ShouldBe(275_000m);
        loaded.VatAmount.ShouldBe(3_682m);
        loaded.PaymentMethod.ShouldBe(SalesPaymentMethod.Debt);
        loaded.Details.Count.ShouldBe(2);
        loaded.Details.ShouldContain(d => d.LineAmount == 200_000m && d.DiscountAllocated == 3_636m && d.VatAmount == 0m && d.VatRate == 0m);
        loaded.Details.ShouldContain(d => d.LineAmount == 75_000m && d.DiscountAllocated == 1_364m && d.VatAmount == 3_682m);
    }

    [Fact]
    public async Task Create_With_Null_VatRate_Should_Persist_Null_And_Zero_Vat()
    {
        var p = await SeedProductAsync("SP-T1B");
        var created = await _service.CreateAsync(NewInput("SO-T1B", Line(p, 2m, 10_000m, null)));

        created.VatAmount.ShouldBe(0m);
        created.NetAmount.ShouldBe(20_000m);

        var loaded = await _service.GetAsync(created.Id);
        loaded.Details.Count.ShouldBe(1);
        loaded.Details[0].VatRate.ShouldBeNull();
        loaded.Details[0].VatAmount.ShouldBe(0m);
    }

    [Fact]
    public async Task Create_Without_Details_Should_Throw()
    {
        var ex = await Should.ThrowAsync<BusinessException>(() => _service.CreateAsync(NewInput("SO-T2")));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderNoDetails);
    }

    [Fact]
    public async Task Create_With_Discount_Over_Total_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T3");
        var input = NewInput("SO-T3", Line(p, 1m, 1_000m, 0m));
        input.DiscountAmount = 1_001m;

        var ex = await Should.ThrowAsync<BusinessException>(() => _service.CreateAsync(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderDiscountInvalid);
    }

    [Fact]
    public async Task Create_With_Invalid_Vat_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T4");
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.CreateAsync(NewInput("SO-T4", Line(p, 1m, 1_000m, 7m))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderVatRateInvalid);
    }

    [Fact]
    public async Task Create_With_Unknown_Product_Should_Throw()
    {
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.CreateAsync(NewInput("SO-T8", Line(Guid.NewGuid(), 1m, 1_000m, 0m))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderProductNotFound);
    }

    [Fact]
    public async Task Create_With_Unknown_Customer_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T8B");
        var input = NewInput("SO-T8B", Line(p, 1m, 1_000m, 0m));
        input.CustomerId = Guid.NewGuid();

        var ex = await Should.ThrowAsync<BusinessException>(() => _service.CreateAsync(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderCustomerNotFound);
    }

    [Fact]
    public async Task Create_With_Lot_Of_Other_Product_Should_Throw()
    {
        var p1 = await SeedProductAsync("SP-T9A");
        var p2 = await SeedProductAsync("SP-T9B");
        var lotOfP2 = await SeedLotAsync("LOT-T9", p2);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.CreateAsync(NewInput("SO-T9", Line(p1, 1m, 1_000m, 0m, lotOfP2))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderLotProductMismatch);
    }

    [Fact]
    public async Task Create_With_Unknown_Lot_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T10");
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.CreateAsync(NewInput("SO-T10", Line(p, 1m, 1_000m, 0m, Guid.NewGuid()))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderLotNotFound);
    }

    [Fact]
    public async Task Create_With_Inactive_Product_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T12");
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await _products.GetAsync(p);
            product.Status = CommonStatus.Inactive;
            await _products.UpdateAsync(product, autoSave: true);
        });

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.CreateAsync(NewInput("SO-T12", Line(p, 1m, 1_000m, 0m))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderProductInactive);
    }

    [Fact]
    public async Task Update_Adding_Inactive_Product_Line_Should_Throw()
    {
        var active = await SeedProductAsync("SP-T12U-A");
        var stopped = await SeedProductAsync("SP-T12U-B");
        var created = await _service.CreateAsync(NewInput("SO-T12U", Line(active, 1m, 1_000m, 0m)));

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await _products.GetAsync(stopped);
            product.Status = CommonStatus.Inactive;
            await _products.UpdateAsync(product, autoSave: true);
        });

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.UpdateAsync(created.Id, NewInput("SO-T12U",
                Line(active, 1m, 1_000m, 0m),
                Line(stopped, 1m, 1_000m, 0m))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderProductInactive);

        // Đơn giữ nguyên 1 dòng
        var loaded = await _service.GetAsync(created.Id);
        loaded.Details.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Create_With_Sold_Out_Lot_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T13");
        var lot = await SeedLotAsync("LOT-T13", p);
        await WithUnitOfWorkAsync(async () =>
        {
            var l = await _lots.GetAsync(lot);
            l.Issue(100m); // hết hàng -> Sold
            await _lots.UpdateAsync(l, autoSave: true);
        });

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.CreateAsync(NewInput("SO-T13", Line(p, 1m, 1_000m, 0m, lot))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderLotNotSellable);
    }

    [Fact]
    public async Task Create_With_Valid_Lot_Should_Succeed()
    {
        var p = await SeedProductAsync("SP-T11");
        var lot = await SeedLotAsync("LOT-T11", p);

        var created = await _service.CreateAsync(NewInput("SO-T11", Line(p, 1m, 1_000m, 0m, lot)));
        var loaded = await _service.GetAsync(created.Id);
        loaded.Details[0].LotId.ShouldBe(lot);
    }

    [Fact]
    public async Task Update_Should_Replace_All_Details_And_Recompute()
    {
        var p = await SeedProductAsync("SP-T5");
        var created = await _service.CreateAsync(NewInput("SO-T5", Line(p, 10m, 20_000m, 10m), Line(p, 1m, 1_000m, 0m)));

        var input = NewInput("SO-T5", Line(p, 2m, 50_000m, 8m));
        input.DiscountAmount = 1_000m;
        input.PaymentMethod = SalesPaymentMethod.BankTransfer;
        var updated = await _service.UpdateAsync(created.Id, input);

        // VAT = (100.000 - 1.000) x 8% = 7.920
        updated.TotalAmount.ShouldBe(100_000m);
        updated.VatAmount.ShouldBe(7_920m);
        updated.NetAmount.ShouldBe(106_920m);

        var loaded = await _service.GetAsync(created.Id);
        loaded.Details.Count.ShouldBe(1);
        loaded.Details[0].LineAmount.ShouldBe(100_000m);
        loaded.Details[0].DiscountAllocated.ShouldBe(1_000m);
        loaded.PaymentMethod.ShouldBe(SalesPaymentMethod.BankTransfer);
    }

    [Fact]
    public async Task Update_Failing_Validation_Should_Keep_Old_Data()
    {
        var p = await SeedProductAsync("SP-T6");
        var created = await _service.CreateAsync(NewInput("SO-T6", Line(p, 1m, 1_000m, 0m)));

        var bad = NewInput("SO-T6", Line(p, 1m, 500m, 0m));
        bad.DiscountAmount = 9_999m;
        await Should.ThrowAsync<BusinessException>(() => _service.UpdateAsync(created.Id, bad));

        var loaded = await _service.GetAsync(created.Id);
        loaded.TotalAmount.ShouldBe(1_000m);
        loaded.Details.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Update_When_Not_Draft_Should_Throw()
    {
        var p = await SeedProductAsync("SP-T7");
        var created = await _service.CreateAsync(NewInput("SO-T7", Line(p, 1m, 1_000m, 0m)));
        await _service.ConfirmAsync(created.Id);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _service.UpdateAsync(created.Id, NewInput("SO-T7", Line(p, 2m, 1_000m, 0m))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderNotDraft);
    }
}
