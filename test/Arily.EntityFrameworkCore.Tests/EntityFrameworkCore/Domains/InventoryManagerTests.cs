using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Crm;
using Arily.Enums;
using Arily.Inventory;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class InventoryManagerTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly InventoryManager _manager;
    private readonly IPurchaseOrderAppService _orderService;
    private readonly IRepository<PurchaseOrder, Guid> _orders;
    private readonly IRepository<WeighingTicket, Guid> _tickets;
    private readonly IRepository<Warehouse, Guid> _warehouses;
    private readonly IRepository<Lot, Guid> _lots;
    private readonly IRepository<InventoryLot, Guid> _inventoryLots;
    private readonly IRepository<FarmerGarden, Guid> _gardens;
    private readonly IRepository<CollectionSession, Guid> _sessions;

    public InventoryManagerTests()
    {
        _manager = GetRequiredService<InventoryManager>();
        _orderService = GetRequiredService<IPurchaseOrderAppService>();
        _orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _tickets = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        _warehouses = GetRequiredService<IRepository<Warehouse, Guid>>();
        _lots = GetRequiredService<IRepository<Lot, Guid>>();
        _inventoryLots = GetRequiredService<IRepository<InventoryLot, Guid>>();
        _gardens = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _sessions = GetRequiredService<IRepository<CollectionSession, Guid>>();
    }

    /// <summary>Tạo kho, đơn Confirmed và các phiếu cân (net = gross - tare, không có chỉ số chất lượng).</summary>
    private async Task<Guid> SeedConfirmedOrderAsync(Guid farmerId, Guid? gardenId, params decimal[] netKgs)
    {
        var orderId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _warehouses.InsertAsync(new Warehouse(Guid.NewGuid(), null, "W-" + Guid.NewGuid().ToString("N")[..8], "Kho test"));
            var order = new PurchaseOrder(orderId, null, Guid.NewGuid(), farmerId, Guid.NewGuid(),
                "PO-" + orderId.ToString("N")[..10], DateTime.UtcNow) { GardenId = gardenId };
            order.Confirm();
            await _orders.InsertAsync(order);
            var i = 0;
            foreach (var net in netKgs)
                await _tickets.InsertAsync(new WeighingTicket(Guid.NewGuid(), null, orderId, $"T-{orderId:N}-{i++}"[..30], net + 1m, 1m, DateTime.UtcNow));
        });
        return orderId;
    }

    private Task<Lot?> LotOfAsync(Guid orderId) => WithUnitOfWorkAsync<Lot?>(async () =>
        (await _lots.GetQueryableAsync()).Where(x => x.SourcePurchaseOrderId == orderId).FirstOrDefault());

    [Fact]
    public async Task Complete_1000kg_Creates_Lot_With_1000_Stock_And_Source()
    {
        var farmerId = Guid.NewGuid();
        var orderId = await SeedConfirmedOrderAsync(farmerId, null, 600m, 400m);

        await _orderService.CompleteAsync(orderId);

        var lot = await LotOfAsync(orderId);
        lot.ShouldNotBeNull();
        lot!.CurrentQuantityKg.ShouldBe(1000m);
        lot.ReceivedQuantityKg.ShouldBe(1000m);
        lot.PurchaseOrderId.ShouldBe(orderId);
        lot.FarmerId.ShouldBe(farmerId);
        lot.GardenId.ShouldBeNull();

        var inv = await WithUnitOfWorkAsync(async () =>
            (await _inventoryLots.GetQueryableAsync()).Where(x => x.LotId == lot.Id).ToList());
        inv.Count.ShouldBe(1);
        inv[0].OnHandQuantityKg.ShouldBe(1000m);
    }

    [Fact]
    public async Task Receive_Twice_Still_One_Lot()
    {
        var orderId = await SeedConfirmedOrderAsync(Guid.NewGuid(), null, 1000m);
        await _orderService.CompleteAsync(orderId);

        // Gọi lại trực tiếp manager (vd job chạy lại) không được tạo lô thứ hai.
        await WithUnitOfWorkAsync(async () =>
        {
            var order = await _orders.GetAsync(orderId);
            var again = await _manager.ReceiveFromPurchaseOrderAsync(order);
            again.ShouldNotBeNull();
        });

        var count = await WithUnitOfWorkAsync(async () =>
            (await _lots.GetQueryableAsync()).Count(x => x.SourcePurchaseOrderId == orderId));
        count.ShouldBe(1);

        // Hoàn tất lại qua AppService bị chặn bởi chuyển trạng thái, lô vẫn 1.
        await Should.ThrowAsync<BusinessException>(() => _orderService.CompleteAsync(orderId));
        (await WithUnitOfWorkAsync(async () =>
            (await _lots.GetQueryableAsync()).Count(x => x.SourcePurchaseOrderId == orderId))).ShouldBe(1);
    }

    [Fact]
    public async Task Lot_Records_GardenId_Of_Order()
    {
        var farmerId = Guid.NewGuid();
        var gardenId = Guid.NewGuid();
        var orderId = await SeedConfirmedOrderAsync(farmerId, gardenId, 500m);
        await _orderService.CompleteAsync(orderId);

        (await LotOfAsync(orderId))!.GardenId.ShouldBe(gardenId);
    }

    [Fact]
    public async Task Complete_When_Manual_Lot_Has_Same_Code_Uses_Suffix_2()
    {
        var orderId = await SeedConfirmedOrderAsync(Guid.NewGuid(), null, 800m);
        var orderNo = await WithUnitOfWorkAsync(async () => (await _orders.GetAsync(orderId)).OrderNo);
        var manualCode = "LOT-" + orderNo;

        // Lô nhập tay trùng mã "LOT-{OrderNo}".
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouseId = (await _warehouses.GetQueryableAsync()).Select(x => x.Id).First();
            await _lots.InsertAsync(new Lot(Guid.NewGuid(), null, manualCode, Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), warehouseId, 50m, DateTime.UtcNow));
        });

        await _orderService.CompleteAsync(orderId);

        var lot = await LotOfAsync(orderId);
        lot.ShouldNotBeNull();
        lot!.LotCode.ShouldBe(manualCode + "-2");
        lot.CurrentQuantityKg.ShouldBe(800m);
    }

    [Fact]
    public async Task Order_Without_Weighing_Tickets_Creates_No_Lot()
    {
        var orderId = await SeedConfirmedOrderAsync(Guid.NewGuid(), null);
        await _orderService.CompleteAsync(orderId);
        (await LotOfAsync(orderId)).ShouldBeNull();
    }

    [Fact]
    public async Task Sell_400_Leaves_600_Then_Sell_700_Is_InsufficientStock()
    {
        var orderId = await SeedConfirmedOrderAsync(Guid.NewGuid(), null, 1000m);
        await _orderService.CompleteAsync(orderId);
        var lotId = (await LotOfAsync(orderId))!.Id;

        await WithUnitOfWorkAsync(async () => await _manager.IssueAsync(lotId, 400m));

        var lot = await WithUnitOfWorkAsync(async () => await _lots.GetAsync(lotId));
        lot.CurrentQuantityKg.ShouldBe(600m);
        lot.Status.ShouldBe(LotStatus.PartialSold);
        (await WithUnitOfWorkAsync(async () =>
            (await _inventoryLots.GetQueryableAsync()).Where(x => x.LotId == lotId).Select(x => x.OnHandQuantityKg).First()))
            .ShouldBe(600m);

        var ex = await Should.ThrowAsync<BusinessException>(
            () => WithUnitOfWorkAsync(async () => await _manager.IssueAsync(lotId, 700m)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.InventoryInsufficientStock);

        (await WithUnitOfWorkAsync(async () => await _lots.GetAsync(lotId))).CurrentQuantityKg.ShouldBe(600m);
    }

    [Fact]
    public async Task Two_Parallel_Issues_Of_700_Only_One_Succeeds()
    {
        var orderId = await SeedConfirmedOrderAsync(Guid.NewGuid(), null, 1000m);
        await _orderService.CompleteAsync(orderId);
        var lotId = (await LotOfAsync(orderId))!.Id;

        async Task<bool> TryIssue()
        {
            try
            {
                await WithUnitOfWorkAsync(async () => await _manager.IssueAsync(lotId, 700m));
                return true;
            }
            catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.InventoryInsufficientStock)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryIssue(), TryIssue());

        results.Count(x => x).ShouldBe(1);
        (await WithUnitOfWorkAsync(async () => await _lots.GetAsync(lotId))).CurrentQuantityKg.ShouldBe(300m);
    }

    [Fact]
    public async Task Create_Order_With_Garden_Of_Other_Farmer_Is_Rejected()
    {
        var farmerA = Guid.NewGuid();
        var farmerB = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var gardenOfB = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _sessions.InsertAsync(new CollectionSession(sessionId, null, "S-" + sessionId.ToString("N")[..8], "Phiên", DateTime.UtcNow, Guid.NewGuid())
            {
                Status = CollectionSessionStatus.Open
            });
            await _gardens.InsertAsync(new FarmerGarden(gardenOfB, null, farmerB, Guid.NewGuid(), "Vườn B"));
        });

        CreatePurchaseOrderDto Dto(Guid farmerId, string no) => new()
        {
            SessionId = sessionId,
            FarmerId = farmerId,
            GardenId = gardenOfB,
            ProductId = Guid.NewGuid(),
            OrderNo = no,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100m,
            UnitPrice = 10_000m
        };

        var ex = await Should.ThrowAsync<BusinessException>(() => _orderService.CreateAsync(Dto(farmerA, "PO-GM-1")));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderGardenMismatch);

        var ok = await _orderService.CreateAsync(Dto(farmerB, "PO-GM-2"));
        ok.GardenId.ShouldBe(gardenOfB);
    }
}
