using System;
using System.ComponentModel.DataAnnotations;

namespace Arily.Collection.WeighingTickets;

public class CreateWeighingTicketDto
{
    [Required]
    public Guid PurchaseOrderId { get; set; }

    [Required]
    [StringLength(50)]
    public string TicketNo { get; set; } = null!;

    [Range(0.001, 100000)]
    public decimal GrossWeightKg { get; set; }

    [Range(0, 100000)]
    public decimal TareWeightKg { get; set; }

    [Required]
    public DateTime WeighedAt { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    /// <summary>Tạp chất đo được (%), 0 đến 100. Bỏ trống = không đo.</summary>
    [Range(0, 100)]
    public decimal? ImpurityPercent { get; set; }

    /// <summary>Độ ẩm đo được (%), 0 đến 100. Bỏ trống = không đo.</summary>
    [Range(0, 100)]
    public decimal? MoisturePercent { get; set; }

    /// <summary>Xác nhận lưu phiếu khi tạp chất/độ ẩm vượt ngưỡng cảnh báo của sản phẩm.</summary>
    public bool ConfirmOverThreshold { get; set; }

    /// <summary>Cân dùng để cân (tuỳ chọn). Bỏ trống = không ghi cân.</summary>
    public Guid? ScaleId { get; set; }

    /// <summary>Khoá idempotency (mobile offline gửi lại request).</summary>
    [StringLength(64)]
    public string? ClientRequestId { get; set; }
}
