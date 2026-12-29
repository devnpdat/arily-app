using System;

namespace Arily.PriceBoard;

/// <summary>
/// Local event sau khi đăng giá (P1-05). Chưa có handler: để vòng sau nối hàng đợi thông báo cho nông dân đã consent.
/// </summary>
[Serializable]
public class PriceBoardPublishedEto
{
    public Guid? TenantId { get; set; }
    public Guid ProductId { get; set; }
    public Guid EntryId { get; set; }
    public DateOnly EffectiveDate { get; set; }
}
