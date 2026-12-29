using System;

namespace Arily.PriceBoard;

/// <summary>
/// Local event sau khi đăng giá (P1-05). Handler báo giá cho nông dân (P1-05b) dùng các field dưới đây,
/// không đọc lại bản ghi vừa insert (handler chạy sau khi UoW của publish đã commit).
/// </summary>
[Serializable]
public class PriceBoardPublishedEto
{
    public Guid? TenantId { get; set; }
    public Guid ProductId { get; set; }
    public Guid EntryId { get; set; }
    public DateOnly EffectiveDate { get; set; }

    /// <summary>Hạng hàng, "" nếu không phân hạng.</summary>
    public string Grade { get; set; } = string.Empty;

    public decimal UnitPricePerKg { get; set; }

    public int Version { get; set; }

    /// <summary>null = bản đầu tiên của khoá (ngày, phiên, hạng); có giá trị = sửa giá.</summary>
    public Guid? SupersedesId { get; set; }
}
