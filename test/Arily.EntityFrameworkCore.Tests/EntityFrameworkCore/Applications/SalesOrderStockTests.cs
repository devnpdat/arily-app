using System;
using System.Collections.Generic;
using System.Linq;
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

public class SalesOrderStockTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ISalesOrderAppService _service;
    private readonly IRepository<Product, Guid> _products;
    private readonly IRepository<Lot, Guid> _lots;
    private readonly IRepository<InventoryLot, Guid> _inventoryLots;

    public SalesOrderStockTests()
    {
        _service = GetRequiredService<ISalesOrderAppService>();
        _products = GetRequiredService<IRepository<Product, Guid>>();
        _lots = GetRequiredService<IRepository<Lot, Guid>>();
        _inventoryLots = GetRequiredService<IRepository<InventoryLot, Guid>>();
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

    /// <summary>Lô có tồn theo lô (Lot) và tồn theo kho (InventoryLot) cùng số lượng.</summary>
    private async Task<Guid> SeedLotAsync(string code, Guid productId, decimal qty)
    {
        var id = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _lots.InsertAsync(
                new Lot(id, null, code, Guid.NewGuid(), Guid.NewGuid(), productId, warehouseId, qty, DateTime.UtcNow),
                autoSave: true);
            await _inventoryLots.InsertAsync(
                new InventoryLot(Guid.NewGuid(), null, warehouseId, id, productId, qty), autoSave: true);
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

    private static CreateUpdateSalesOrderDetailDto Line(Guid productId, decimal qty, Guid? lotId) => new()
    {
        ProductId = productId,
        LotId = lotId,
        QuantityKg = qty,
        UnitPrice = 10_000m,
        VatRate = 0m
    };

    private async Task<Guid> CreateConfirmedAsync(string orderNo, params CreateUpdateSalesOrderDetailDto[] lines)
    {
        var created = await _service.CreateAsync(NewInput(orderNo, lines));
        await _service.ConfirmAsync(created.Id);
        return created.Id;
    }

    private Task<decimal> LotQtyAsync(Guid lotId) =>
        WithUnitOfWorkAsync(async () => (await _lots.GetAsync(lotId)).CurrentQuantityKg);

    private Task<decimal> OnHandAsync(Guid lotId) =>
        WithUnitOfWorkAsync(async () =>
            (await _inventoryLots.GetQueryableAsync()).Where(x => x.LotId == lotId).Select(x => x.OnHandQuantityKg).First());

    [Fact]
    public async Task Deliver_Should_Issue_Stock_Per_Lot_Summing_Duplicate_Lines()
    {
        var p = await SeedProductAsync("SP-ST1");
        var lotA = await SeedLotAsync("LOT-ST1A", p, 100m);
        var lotB = await SeedLotAsync("LOT-ST1B", p, 50m);
        var id = await CreateConfirmedAsync("SO-ST1", Line(p, 10m, lotA), Line(p, 15m, lotA), Line(p, 20m, lotB));

        var dto = await _service.DeliverAsync(id);

        dto.Status.ShouldBe(SalesOrderStatus.Delivered);
        dto.StockIssuedAt.ShouldNotBeNull();
        (await LotQtyAsync(lotA)).ShouldBe(75m);
        (await OnHandAsync(lotA)).ShouldBe(75m);
        (await LotQtyAsync(lotB)).ShouldBe(30m);
        (await OnHandAsync(lotB)).ShouldBe(30m);
    }

    [Fact]
    public async Task Deliver_Over_Stock_Should_Throw_Keep_Confirmed_And_Not_Touch_Any_Lot()
    {
        var p = await SeedProductAsync("SP-ST2");
        var lotA = await SeedLotAsync("LOT-ST2A", p, 100m);
        var lotB = await SeedLotAsync("LOT-ST2B", p, 10m);
        var id = await CreateConfirmedAsync("SO-ST2", Line(p, 40m, lotA), Line(p, 20m, lotB));

        var ex = await Should.ThrowAsync<BusinessException>(() => _service.DeliverAsync(id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.InventoryInsufficientStock);

        var dto = await _service.GetAsync(id);
        dto.Status.ShouldBe(SalesOrderStatus.Confirmed);
        dto.StockIssuedAt.ShouldBeNull();
        (await LotQtyAsync(lotA)).ShouldBe(100m);
        (await OnHandAsync(lotA)).ShouldBe(100m);
        (await LotQtyAsync(lotB)).ShouldBe(10m);
        (await OnHandAsync(lotB)).ShouldBe(10m);
    }

    [Fact]
    public async Task Deliver_Lines_Without_Lot_Should_Not_Fail_And_Leave_StockIssuedAt_Null()
    {
        var p = await SeedProductAsync("SP-ST3");
        var id = await CreateConfirmedAsync("SO-ST3", Line(p, 10m, null));

        var dto = await _service.DeliverAsync(id);

        dto.Status.ShouldBe(SalesOrderStatus.Delivered);
        dto.StockIssuedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Deliver_Reports_Unallocated_Line_Count_And_Only_Issues_Allocated_Lines()
    {
        var p = await SeedProductAsync("SP-ST6");
        var lot = await SeedLotAsync("LOT-ST6", p, 100m);
        var id = await CreateConfirmedAsync("SO-ST6", Line(p, 10m, lot), Line(p, 5m, null), Line(p, 7m, null));

        var dto = await _service.DeliverAsync(id);

        dto.UnallocatedLineCount.ShouldBe(2);
        dto.StockIssuedAt.ShouldNotBeNull();
        (await LotQtyAsync(lot)).ShouldBe(90m);
        (await OnHandAsync(lot)).ShouldBe(90m);
    }

    [Fact]
    public async Task Deliver_Twice_In_Two_Separate_Uows_Should_Issue_Once_And_Reject_Second()
    {
        var p = await SeedProductAsync("SP-ST7");
        var lot = await SeedLotAsync("LOT-ST7", p, 100m);
        var id = await CreateConfirmedAsync("SO-ST7", Line(p, 30m, lot));

        await WithUnitOfWorkAsync(() => _service.DeliverAsync(id));
        await Should.ThrowAsync<UserFriendlyException>(() => WithUnitOfWorkAsync(() => _service.DeliverAsync(id)));

        (await LotQtyAsync(lot)).ShouldBe(70m);
        (await OnHandAsync(lot)).ShouldBe(70m);
    }

    [Fact]
    public async Task Deliver_Twice_Should_Fail_And_Not_Issue_Again()
    {
        var p = await SeedProductAsync("SP-ST4");
        var lot = await SeedLotAsync("LOT-ST4", p, 100m);
        var id = await CreateConfirmedAsync("SO-ST4", Line(p, 30m, lot));
        await _service.DeliverAsync(id);

        await Should.ThrowAsync<UserFriendlyException>(() => _service.DeliverAsync(id));

        (await LotQtyAsync(lot)).ShouldBe(70m);
        (await OnHandAsync(lot)).ShouldBe(70m);
    }

    [Fact]
    public async Task Deliver_Twice_In_Parallel_Should_Issue_Stock_Exactly_Once()
    {
        var p = await SeedProductAsync("SP-ST5");
        var lot = await SeedLotAsync("LOT-ST5", p, 100m);
        var id = await CreateConfirmedAsync("SO-ST5", Line(p, 30m, lot));

        // Hai request giao cùng lúc: khoá theo đơn làm request sau đọc lại đơn đã Delivered và bị từ chối.
        var results = await Task.WhenAll(
            Task.Run(async () => { try { await WithUnitOfWorkAsync(() => _service.DeliverAsync(id)); return (Exception?)null; } catch (Exception e) { return e; } }),
            Task.Run(async () => { try { await WithUnitOfWorkAsync(() => _service.DeliverAsync(id)); return (Exception?)null; } catch (Exception e) { return e; } }));

        results.Count(e => e == null).ShouldBe(1);
        results.Single(e => e != null).ShouldBeOfType<UserFriendlyException>();

        (await LotQtyAsync(lot)).ShouldBe(70m);
        (await OnHandAsync(lot)).ShouldBe(70m);
        (await _service.GetAsync(id)).Status.ShouldBe(SalesOrderStatus.Delivered);
    }

    [Fact]
    public async Task Update_And_Delete_Delivered_Order_Should_Be_Blocked()
    {
        var p = await SeedProductAsync("SP-ST5");
        var lot = await SeedLotAsync("LOT-ST5", p, 100m);
        var id = await CreateConfirmedAsync("SO-ST5", Line(p, 30m, lot));
        await _service.DeliverAsync(id);

        var upd = await Should.ThrowAsync<BusinessException>(
            () => _service.UpdateAsync(id, NewInput("SO-ST5", Line(p, 1m, lot))));
        upd.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderAlreadyDelivered);

        var del = await Should.ThrowAsync<BusinessException>(() => _service.DeleteAsync(id));
        del.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderAlreadyDelivered);

        var dto = await _service.GetAsync(id);
        dto.Details.Sum(x => x.QuantityKg).ShouldBe(30m);
    }
}
