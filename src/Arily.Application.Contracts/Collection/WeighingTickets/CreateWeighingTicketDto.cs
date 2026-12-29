using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Collection.WeighingTickets;

public class CreateWeighingTicketDto
{
    [Required]
    public Guid PurchaseOrderId { get; set; }

    [Required]
    [StringLength(50)]
    public string TicketNo { get; set; } = null!;

    /// <summary>Đơn vị của <see cref="GrossWeightKg"/> và <see cref="TareWeightKg"/>. Mặc định kg (client cũ không gửi).</summary>
    [EnumDataType(typeof(WeightUnit))]
    public WeightUnit InputUnit { get; set; } = WeightUnit.Kg;

    /// <summary>
    /// Cân bì. Tên giữ nguyên để tương thích client cũ, nhưng khi <see cref="InputUnit"/> ≠ Kg
    /// thì đây là giá trị THEO ĐƠN VỊ ĐÃ CHỌN (vd InputUnit = Ta, 12.5 = 12,5 tạ = 1250 kg).
    /// Server quy đổi sang kg rồi mới kiểm tra: kg trong (0, 100000], tối đa 3 chữ số thập phân.
    /// </summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal GrossWeightKg { get; set; }

    /// <summary>
    /// Bao bì, cùng đơn vị với <see cref="GrossWeightKg"/> (xem <see cref="InputUnit"/>).
    /// Sau khi quy đổi sang kg phải trong [0, Gross).
    /// </summary>
    [Range(typeof(decimal), "0", "1000000000")]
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
