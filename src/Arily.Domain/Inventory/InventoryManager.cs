using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace Arily.Inventory;

/// <summary>
/// Nhập lô từ đơn mua đã hoàn tất và xuất (bán) khỏi lô (P2-06).
/// Nguồn sự thật của tồn lô là <see cref="Lot.CurrentQuantityKg"/>; <see cref="InventoryLot.OnHandQuantityKg"/> (tồn theo kho)
/// được cập nhật cùng lúc trong cùng UoW.
/// Khoá phân tán theo tenant + đơn mua (nhập) và tenant + lô (xuất), giữ tới khi UoW dispose
/// (cùng cách <c>FarmerDebtLedgerManager</c>) để hai lệnh đồng thời không cùng đọc một số tồn.
/// </summary>
public class InventoryManager : DomainService
{
    public const int LotCodeMaxLength = 50;
    private const string LotCodePrefix = "LOT-";
    private const int MaxLotCodeAttempts = 10;
    public const string DefaultWarehouseCode = "MAC-DINH";
    private const string DefaultWarehouseName = "Kho mặc định";

    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly IRepository<InventoryLot, Guid> _inventoryLotRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IAbpDistributedLock _distributedLock;

    public InventoryManager(
        IRepository<Lot, Guid> lotRepository,
        IRepository<InventoryLot, Guid> inventoryLotRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        IAbpDistributedLock distributedLock)
    {
        _gardenRepository = gardenRepository;
        _lotRepository = lotRepository;
        _inventoryLotRepository = inventoryLotRepository;
        _warehouseRepository = warehouseRepository;
        _ticketRepository = ticketRepository;
        _distributedLock = distributedLock;
    }

    /// <summary>
    /// Tạo lô từ đơn mua đã Completed. Khối lượng = tổng PayableWeightKg của phiếu cân chưa xoá.
    /// Idempotent: đã có lô nguồn từ đơn này thì trả lô cũ. Đơn không có phiếu cân (tổng = 0) thì không tạo lô, trả null.
    /// Kho: kho Active tạo sớm nhất của tenant; chưa có kho nào thì tự tạo kho mặc định.
    /// </summary>
    public async Task<Lot?> ReceiveFromPurchaseOrderAsync(PurchaseOrder order)
    {
        Check.NotNull(order, nameof(order));
        if (order.Status != PurchaseOrderStatus.Completed)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderInvalidStatusTransition)
                .WithData("From", order.Status)
                .WithData("To", PurchaseOrderStatus.Completed);

        await AcquireLockAsync($"PO:{order.Id}");

        var lotQuery = (await _lotRepository.GetQueryableAsync()).Where(x => x.SourcePurchaseOrderId == order.Id);
        var existing = await AsyncExecuter.FirstOrDefaultAsync(lotQuery);
        if (existing != null)
            return existing;

        // Cộng trong bộ nhớ: SQLite (test) không hỗ trợ SUM decimal; số phiếu của một đơn nhỏ.
        var ticketQuery = (await _ticketRepository.GetQueryableAsync())
            .Where(x => x.PurchaseOrderId == order.Id)
            .Select(x => x.PayableWeightKg);
        var total = (await AsyncExecuter.ToListAsync(ticketQuery)).Sum();
        if (total <= 0)
            return null;

        var warehouse = await GetOrCreateDefaultWarehouseAsync();

        var code = await ResolveFreeLotCodeAsync(order.OrderNo);
        var lot = new Lot(GuidGenerator.Create(), CurrentTenant.Id, code, order.Id, order.FarmerId,
            order.ProductId, warehouse.Id, total, Clock.Now);
        lot.SetSource(order.Id, order.GardenId);
        if (order.GardenId.HasValue)
        {
            var gardenId = order.GardenId.Value;
            var codeQuery = (await _gardenRepository.GetQueryableAsync())
                .Where(g => g.Id == gardenId)
                .Select(g => g.GrowingAreaCode);
            var codes = await AsyncExecuter.ToListAsync(codeQuery);
            if (codes.Count > 0)
                lot.SnapshotGrowingAreaCode(codes[0]);
        }
        await _lotRepository.InsertAsync(lot, autoSave: true);

        await _inventoryLotRepository.InsertAsync(
            new InventoryLot(GuidGenerator.Create(), CurrentTenant.Id, warehouse.Id, lot.Id, lot.ProductId, total),
            autoSave: true);

        return lot;
    }

    /// <summary>
    /// Xuất khỏi lô. Khoá theo tenant + lô, đọc lại lô sau khi có khoá, kiểm đủ hàng rồi mới trừ.
    /// Không đủ: <see cref="ArilyDomainErrorCodes.InventoryInsufficientStock"/>. Tồn không bao giờ âm.
    /// </summary>
    public async Task<Lot> IssueAsync(Guid lotId, decimal quantityKg)
    {
        Lot.ValidateQuantity(quantityKg);
        await AcquireLockAsync($"Lot:{lotId}");

        var lot = await _lotRepository.FindAsync(lotId)
            ?? throw new BusinessException(ArilyDomainErrorCodes.InventoryLotNotFound).WithData("LotId", lotId);

        var invQuery = (await _inventoryLotRepository.GetQueryableAsync())
            .Where(x => x.LotId == lotId && x.WarehouseId == lot.WarehouseId);
        var inv = await AsyncExecuter.FirstOrDefaultAsync(invQuery);

        // Kiểm cả tồn khả dụng theo kho (OnHand - Reserved) trước khi đổi bất cứ thứ gì.
        if (inv != null && quantityKg > inv.AvailableQuantityKg)
            throw new BusinessException(ArilyDomainErrorCodes.InventoryInsufficientStock)
                .WithData("LotId", lotId)
                .WithData("Requested", quantityKg)
                .WithData("Available", Math.Max(0m, inv.AvailableQuantityKg));

        lot.Issue(quantityKg);
        await _lotRepository.UpdateAsync(lot, autoSave: true);

        if (inv != null)
        {
            inv.OnHandQuantityKg -= quantityKg;
            inv.LastUpdatedAt = Clock.Now;
            await _inventoryLotRepository.UpdateAsync(inv, autoSave: true);
        }

        return lot;
    }

    /// <summary>
    /// Xuất nhiều lô một lần: sắp theo LotId, lấy khoá tất cả lô, kiểm đủ hàng TOÀN BỘ lô, rồi mới trừ.
    /// Lô nào thiếu thì ném <see cref="ArilyDomainErrorCodes.InventoryInsufficientStock"/> khi chưa trừ lô nào
    /// (không phụ thuộc UoW rollback). Mỗi LotId chỉ xuất hiện một lần trong <paramref name="quantities"/>.
    /// </summary>
    public async Task IssueManyAsync(System.Collections.Generic.IReadOnlyDictionary<Guid, decimal> quantities)
    {
        Check.NotNull(quantities, nameof(quantities));
        var ordered = quantities.OrderBy(x => x.Key).ToList();

        foreach (var item in ordered)
        {
            Lot.ValidateQuantity(item.Value);
            await AcquireLockAsync($"Lot:{item.Key}");
        }

        foreach (var item in ordered)
        {
            var lot = await _lotRepository.FindAsync(item.Key)
                ?? throw new BusinessException(ArilyDomainErrorCodes.InventoryLotNotFound).WithData("LotId", item.Key);
            var invQuery = (await _inventoryLotRepository.GetQueryableAsync())
                .Where(x => x.LotId == item.Key && x.WarehouseId == lot.WarehouseId);
            var inv = await AsyncExecuter.FirstOrDefaultAsync(invQuery);

            var sellable = lot.Status == LotStatus.InStock || lot.Status == LotStatus.PartialSold;
            if (!sellable || item.Value > lot.CurrentQuantityKg || (inv != null && item.Value > inv.AvailableQuantityKg))
                throw new BusinessException(ArilyDomainErrorCodes.InventoryInsufficientStock)
                    .WithData("LotId", item.Key)
                    .WithData("Requested", item.Value)
                    .WithData("Available", sellable ? Math.Max(0m, inv != null ? Math.Min(lot.CurrentQuantityKg, inv.AvailableQuantityKg) : lot.CurrentQuantityKg) : 0m);
        }

        foreach (var item in ordered)
            await IssueAsync(item.Key, item.Value);
    }

    /// <summary>
    /// Kho Active tạo sớm nhất của tenant. Tenant chưa có kho nào thì tạo kho mặc định
    /// (khoá theo tenant; unique index TenantId + Code là lớp chặn cuối).
    /// </summary>
    private async Task<Warehouse> GetOrCreateDefaultWarehouseAsync()
    {
        var query = (await _warehouseRepository.GetQueryableAsync())
            .Where(x => x.Status == CommonStatus.Active)
            .OrderBy(x => x.CreationTime).ThenBy(x => x.Id);
        var found = await AsyncExecuter.FirstOrDefaultAsync(query);
        if (found != null)
            return found;

        await AcquireLockAsync("DefaultWarehouse");
        found = await AsyncExecuter.FirstOrDefaultAsync(query);
        if (found != null)
            return found;

        var created = new Warehouse(GuidGenerator.Create(), CurrentTenant.Id, DefaultWarehouseCode, DefaultWarehouseName);
        await _warehouseRepository.InsertAsync(created, autoSave: true);
        return created;
    }

    /// <summary>
    /// Mã lô "LOT-{OrderNo}"; nếu đã có lô (vd nhập tay) dùng mã này thì thêm hậu tố "-2", "-3"... (tối đa 10 lần thử),
    /// luôn giữ ≤ <see cref="LotCodeMaxLength"/> ký tự. Unique (TenantId, LotCode) vẫn là lớp chặn cuối.
    /// </summary>
    private async Task<string> ResolveFreeLotCodeAsync(string orderNo)
    {
        var baseCode = LotCodePrefix + orderNo;

        // Unique index (TenantId, LotCode) không lọc IsDeleted: mã của lô đã xoá mềm cũng coi là đã dùng.
        using (LazyServiceProvider.LazyGetRequiredService<IDataFilter>().Disable<ISoftDelete>())
        {
            var lots = await _lotRepository.GetQueryableAsync();

            for (var attempt = 1; attempt <= MaxLotCodeAttempts; attempt++)
            {
                var suffix = attempt == 1 ? string.Empty : "-" + attempt;
                var maxBase = LotCodeMaxLength - suffix.Length;
                var candidate = (baseCode.Length <= maxBase ? baseCode : baseCode.Substring(0, maxBase)) + suffix;

                if (!await AsyncExecuter.AnyAsync(lots.Where(x => x.LotCode == candidate)))
                    return candidate;
            }
        }

        throw new BusinessException(ArilyDomainErrorCodes.InventoryLotCodeConflict).WithData("OrderNo", orderNo);
    }

    /// <summary>Có UoW: giữ khoá tới khi UoW dispose, gọi lại cùng khoá trong UoW không lấy lần 2. Không UoW: chỉ kiểm tra rồi nhả.</summary>
    private async Task AcquireLockAsync(string name)
    {
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;
        var key = $"Inventory:{CurrentTenant.Id}:{name}";

        if (uow != null && uow.Items.ContainsKey(key))
            return;

        var handle = await _distributedLock.TryAcquireAsync(key, LockTimeout);
        if (handle == null)
            throw new BusinessException(ArilyDomainErrorCodes.InventoryBusy);

        if (uow == null)
        {
            await handle.DisposeAsync();
            return;
        }

        uow.Items[key] = handle;
        uow.Disposed += (_, _) => handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
