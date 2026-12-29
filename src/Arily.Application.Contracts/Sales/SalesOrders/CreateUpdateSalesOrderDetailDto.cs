using System;
using System.ComponentModel.DataAnnotations;

namespace Arily.Sales.SalesOrders;

public class CreateUpdateSalesOrderDetailDto
{
    [Required]
    public Guid ProductId { get; set; }

    public Guid? LotId { get; set; }

    /// <summary>Số lượng (kg), phải &gt; 0 (domain kiểm tra).</summary>
    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal QuantityKg { get; set; }

    /// <summary>Đơn giá VND/kg, ≥ 0</summary>
    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal UnitPrice { get; set; }

    /// <summary>Thuế suất VAT (%): 0, 5, 8 hoặc 10 (domain kiểm tra); null = không chịu thuế (KCT).</summary>
    public decimal? VatRate { get; set; }
}
