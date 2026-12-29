using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Inventory.Lots;

public class LotDto : FullAuditedEntityDto<Guid>
{
    public string LotCode { get; set; } = null!;
    public Guid PurchaseOrderId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid ProductId { get; set; }
    public Guid WarehouseId { get; set; }
    public decimal ReceivedQuantityKg { get; set; }
    public decimal CurrentQuantityKg { get; set; }
    public DateTime ReceivedAt { get; set; }
    public LotStatus Status { get; set; }
    public string? Note { get; set; }
    public Guid? GardenId { get; set; }
    public Guid? SourcePurchaseOrderId { get; set; }
    public string? GrowingAreaCode { get; set; }
    public string? PackingHouseCode { get; set; }
    public DateOnly? HarvestDate { get; set; }
    public string? DestinationMarket { get; set; }

    /// <summary>Cảnh báo tuân thủ xuất khẩu, tính lúc đọc, không lưu. Xem <see cref="LotComplianceWarnings"/>.</summary>
    public string[] ComplianceWarnings { get; set; } = Array.Empty<string>();

    /// <summary>Kết quả kiểm nghiệm mới nhất của mỗi chất (theo ngày lấy mẫu). Tính lúc đọc, không lưu.</summary>
    public LotLabTestSummaryDto[] LabTestSummary { get; set; } = Array.Empty<LotLabTestSummaryDto>();
}
