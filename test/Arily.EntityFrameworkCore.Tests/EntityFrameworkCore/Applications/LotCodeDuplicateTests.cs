using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Inventory;
using Arily.Inventory.Lots;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class LotCodeDuplicateTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ILotAppService _service;

    public LotCodeDuplicateTests()
    {
        _service = GetRequiredService<ILotAppService>();
    }

    private static CreateLotDto NewInput(string code) => new()
    {
        LotCode = code,
        PurchaseOrderId = Guid.NewGuid(),
        FarmerId = Guid.NewGuid(),
        ProductId = Guid.NewGuid(),
        WarehouseId = Guid.NewGuid(),
        ReceivedQuantityKg = 10m,
        ReceivedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task Create_With_Live_Duplicate_Code_Should_Throw_BusinessException()
    {
        await WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-1")));

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-1"))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.InventoryLotCodeDuplicate);
    }

    [Fact]
    public async Task Create_With_Code_Of_Soft_Deleted_Lot_Should_Throw_BusinessException()
    {
        var first = await WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-2")));
        await WithUnitOfWorkAsync(() => _service.DeleteAsync(first.Id));

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-2"))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.InventoryLotCodeDuplicate);
    }

    [Fact]
    public async Task ResolveFreeLotCode_Skips_Code_Of_Soft_Deleted_Lot()
    {
        var orderId = Guid.NewGuid();
        var orderNo = "PO-" + orderId.ToString("N")[..10];
        var takenCode = "LOT-" + orderNo;

        // Lô giữ mã "LOT-{OrderNo}" rồi bị xoá mềm
        var old = await WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput(takenCode)));
        await WithUnitOfWorkAsync(() => _service.DeleteAsync(old.Id));

        var orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        var tickets = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        var warehouses = GetRequiredService<IRepository<Warehouse, Guid>>();
        var lots = GetRequiredService<IRepository<Lot, Guid>>();
        var orderService = GetRequiredService<IPurchaseOrderAppService>();

        await WithUnitOfWorkAsync(async () =>
        {
            await warehouses.InsertAsync(new Warehouse(Guid.NewGuid(), null, "W-" + Guid.NewGuid().ToString("N")[..8], "Kho test"));
            var order = new PurchaseOrder(orderId, null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), orderNo, DateTime.UtcNow);
            order.Confirm();
            await orders.InsertAsync(order);
            await tickets.InsertAsync(new WeighingTicket(
                Guid.NewGuid(), null, orderId, $"T-{orderId:N}"[..30], 501m, 1m, DateTime.UtcNow));
        });

        await orderService.CompleteAsync(orderId);

        var lot = await WithUnitOfWorkAsync(async () =>
            (await lots.GetQueryableAsync()).Where(x => x.SourcePurchaseOrderId == orderId).ToList());
        lot.Count.ShouldBe(1);
        lot[0].LotCode.ShouldNotBe(takenCode);
        lot[0].LotCode.ShouldStartWith(takenCode + "-");
    }
}
