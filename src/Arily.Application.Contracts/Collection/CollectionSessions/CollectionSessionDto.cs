using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.CollectionSessions;

public class CollectionSessionDto : FullAuditedEntityDto<Guid>
{
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public DateTime SessionDate { get; set; }
    public Guid ProductCategoryId { get; set; }
    public string? RegionProvinceCode { get; set; }
    public string? RegionDistrictCode { get; set; }
    public Guid? BuyerUserId { get; set; }
    public CollectionSessionStatus Status { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? Note { get; set; }

    /// <summary>Tổng kg (ExpectedQuantityKg) các đơn của phiên, bỏ đơn đã huỷ. Tính lúc đọc, không lưu.</summary>
    public decimal TotalQuantityKg { get; set; }

    /// <summary>Tổng tiền hàng (GrossAmount) các đơn của phiên, bỏ đơn đã huỷ. Tính lúc đọc, không lưu.</summary>
    public decimal TotalAmount { get; set; }

    /// <summary>Số đơn của phiên, bỏ đơn đã huỷ.</summary>
    public int OrderCount { get; set; }
}
