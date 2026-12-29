using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Arily.PriceBoard;

public class PublishPriceInput
{
    [Required]
    public Guid ProductId { get; set; }

    /// <summary>Loại hàng, ví dụ "Loại 1", "Hàng xô". Null/rỗng = không phân loại.</summary>
    [StringLength(50)]
    public string? Grade { get; set; }

    /// <summary>Đ/kg. Phải &gt; 0 và ≤ 10.000.000.</summary>
    public decimal UnitPricePerKg { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }

    /// <summary>Số phiên trong ngày, mặc định 1.</summary>
    public int? SessionNo { get; set; }

    [Required]
    public Guid ClientRequestId { get; set; }

    /// <summary>Bắt buộc true khi giá đổi hơn 50% so với bản trước của cùng khoá.</summary>
    public bool ConfirmLargeChange { get; set; }
}

public class PriceBoardEntryDto
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public int SessionNo { get; set; }
    public string? Grade { get; set; }
    public decimal UnitPricePerKg { get; set; }
    public string? Note { get; set; }
    public int Version { get; set; }
    public Guid? SupersedesId { get; set; }
    public DateTime PublishedAt { get; set; }
}

public class TodayPriceDto : PriceBoardEntryDto
{
    /// <summary>Giá hôm qua của cùng khoá (Session, Grade); null nếu không có.</summary>
    public decimal? YesterdayPricePerKg { get; set; }

    /// <summary>Chênh lệch đ/kg so với hôm qua; null nếu không có giá hôm qua.</summary>
    public decimal? ChangeAmount { get; set; }

    /// <summary>Chênh lệch % so với hôm qua (làm tròn 2 số lẻ); null nếu không có giá hôm qua.</summary>
    public decimal? ChangePercent { get; set; }
}
