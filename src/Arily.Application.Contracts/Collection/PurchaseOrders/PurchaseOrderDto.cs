using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.PurchaseOrders;

public class PurchaseOrderDto : FullAuditedEntityDto<Guid>
{
    public Guid SessionId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid? GardenId { get; set; }
    public Guid ProductId { get; set; }
    public string OrderNo { get; set; } = null!;
    public DateTime PurchaseDate { get; set; }
    public decimal ExpectedQuantityKg { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal AdvanceAmount { get; set; }
    public decimal LossAmount { get; set; }
    public decimal NetPayableAmount { get; set; }
    public PurchaseOrderStatus Status { get; set; }
    public string? Note { get; set; }

    /// <summary>Số khiếu nại chưa Resolved/Withdrawn của đơn (không chặn Complete).</summary>
    public int OpenDisputeCount { get; set; }

    /// <summary>P1-05: true khi UnitPrice thấp hơn giá niêm yết hiệu lực hôm đó quá 5%. Chỉ cảnh báo, không chặn. Null = chưa tính.</summary>
    public bool? BelowPostedPrice { get; set; }

    /// <summary>P1-05: giá niêm yết (đ/kg) dùng để so sánh; null nếu không có giá niêm yết.</summary>
    public decimal? PostedPricePerKg { get; set; }

    /// <summary>P3-04: true khi có giá hẹn đã xác nhận (cùng nông dân, sản phẩm, ngày đơn trong khoảng thu hoạch) cao hơn UnitPrice. Chỉ cảnh báo, không chặn.</summary>
    public bool BelowCommittedPrice { get; set; }

    /// <summary>P3-04: giá hẹn dùng để so sánh khi <see cref="BelowCommittedPrice"/> = true.</summary>
    public Guid? PriceCommitmentId { get; set; }
}
