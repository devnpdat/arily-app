using System;
using Arily.Crm;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Inventory;

/// <summary>Lô hàng gốc sau thu mua. Ví dụ: SR-TG-2303</summary>
public class Lot : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public string LotCode { get; set; } = null!;
    public Guid PurchaseOrderId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid ProductId { get; set; }
    public Guid WarehouseId { get; set; }

    /// <summary>Sản lượng nhập lô (kg)</summary>
    public decimal ReceivedQuantityKg { get; set; }

    /// <summary>Sản lượng hiện tại còn lại (kg)</summary>
    public decimal CurrentQuantityKg { get; set; }

    public DateTime ReceivedAt { get; set; }
    public LotStatus Status { get; set; }
    public string? Note { get; set; }

    /// <summary>Vườn nguồn của lô (truy xuất nguồn gốc); null nếu đơn mua không ghi vườn.</summary>
    public Guid? GardenId { get; private set; }

    /// <summary>Đơn mua đã sinh ra lô này (tự động khi hoàn tất đơn); null với lô nhập tay. Duy nhất theo tenant.</summary>
    public Guid? SourcePurchaseOrderId { get; private set; }

    /// <summary>Mã vùng trồng (PUC) chụp từ vườn lúc nhận lô, hoặc nhập tay.</summary>
    public string? GrowingAreaCode { get; private set; }

    /// <summary>Mã cơ sở đóng gói (PHC).</summary>
    public string? PackingHouseCode { get; private set; }

    public DateOnly? HarvestDate { get; private set; }

    /// <summary>Thị trường đích, ISO 3166-1 alpha-2 viết hoa (CN, VN, US...).</summary>
    public string? DestinationMarket { get; private set; }

    protected Lot() { }

    /// <summary>
    /// Đặt toàn bộ hồ sơ xuất khẩu của lô. Chuẩn hoá và kiểm tra hết trước khi gán.
    /// null/rỗng = xoá giá trị đó (service quyết định giữ nguyên hay xoá trước khi gọi).
    /// </summary>
    public void SetOrigin(string? growingAreaCode, string? packingHouseCode, DateOnly? harvestDate, string? destinationMarket)
    {
        var gac = ExportCodeNormalizer.NormalizeGrowingAreaCode(growingAreaCode);
        var phc = ExportCodeNormalizer.NormalizePackingHouseCode(packingHouseCode);
        var market = ExportCodeNormalizer.NormalizeDestinationMarket(destinationMarket);
        GrowingAreaCode = gac;
        PackingHouseCode = phc;
        HarvestDate = harvestDate;
        DestinationMarket = market;
    }

    /// <summary>Chụp mã vùng trồng của vườn nguồn (đã chuẩn hoá ở vườn).</summary>
    public void SnapshotGrowingAreaCode(string? code)
    {
        GrowingAreaCode = code;
    }

    /// <summary>Đánh dấu lô được sinh từ đơn mua và vườn nguồn.</summary>
    public void SetSource(Guid purchaseOrderId, Guid? gardenId)
    {
        SourcePurchaseOrderId = purchaseOrderId;
        GardenId = gardenId;
    }

    /// <summary>
    /// Xuất (bán) khối lượng khỏi lô. Số lượng &gt; 0, tối đa 3 chữ số thập phân.
    /// Không đủ hàng hoặc lô không ở trạng thái bán được: <see cref="ArilyDomainErrorCodes.InventoryInsufficientStock"/>.
    /// Kiểm tra xong mới đổi dữ liệu nên lỗi không để lô nửa vời.
    /// </summary>
    public void Issue(decimal quantityKg)
    {
        ValidateQuantity(quantityKg);

        if ((Status != LotStatus.InStock && Status != LotStatus.PartialSold) || quantityKg > CurrentQuantityKg)
            throw new BusinessException(ArilyDomainErrorCodes.InventoryInsufficientStock)
                .WithData("LotId", Id)
                .WithData("Requested", quantityKg)
                .WithData("Available", Status == LotStatus.InStock || Status == LotStatus.PartialSold ? CurrentQuantityKg : 0m);

        CurrentQuantityKg -= quantityKg;
        Status = CurrentQuantityKg == 0 ? LotStatus.Sold : LotStatus.PartialSold;
    }

    public static void ValidateQuantity(decimal quantityKg)
    {
        if (quantityKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.InventoryQuantityInvalid);
        if (Math.Round(quantityKg, 3) != quantityKg)
            throw new BusinessException(ArilyDomainErrorCodes.WeightTooPrecise);
    }

    public Lot(Guid id, Guid? tenantId, string lotCode, Guid purchaseOrderId, Guid farmerId, Guid productId, Guid warehouseId, decimal receivedQuantityKg, DateTime receivedAt) : base(id)
    {
        TenantId = tenantId;
        LotCode = lotCode;
        PurchaseOrderId = purchaseOrderId;
        FarmerId = farmerId;
        ProductId = productId;
        WarehouseId = warehouseId;
        ReceivedQuantityKg = receivedQuantityKg;
        CurrentQuantityKg = receivedQuantityKg;
        ReceivedAt = receivedAt;
        Status = LotStatus.InStock;
    }
}
