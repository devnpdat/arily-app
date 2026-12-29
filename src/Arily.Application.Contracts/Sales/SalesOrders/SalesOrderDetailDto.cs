using System;

namespace Arily.Sales.SalesOrders;

public class SalesOrderDetailDto
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid? LotId { get; set; }
    public decimal QuantityKg { get; set; }
    public decimal UnitPrice { get; set; }
    /// <summary>null = không chịu thuế (KCT)</summary>
    public decimal? VatRate { get; set; }
    public decimal LineAmount { get; set; }
    public decimal DiscountAllocated { get; set; }
    public decimal VatAmount { get; set; }
}
