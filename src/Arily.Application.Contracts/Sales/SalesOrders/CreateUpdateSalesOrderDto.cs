using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Sales.SalesOrders;

public class CreateUpdateSalesOrderDto
{
    /// <summary>Để trống khi tạo mới thì server tự sinh (BH + yyMMdd-NNNN).</summary>
    [StringLength(50)]
    public string? OrderNo { get; set; }

    [Required]
    public Guid CustomerId { get; set; }

    [Required]
    public DateTime OrderDate { get; set; }

    public DateTime? DeliveryDate { get; set; }

    /// <summary>Server tự tính mọi tổng từ Details; client không gửi TotalAmount.</summary>
    [Range(0, 100000000000)]
    public decimal DiscountAmount { get; set; }

    public SalesPaymentMethod PaymentMethod { get; set; } = SalesPaymentMethod.Cash;

    public List<CreateUpdateSalesOrderDetailDto> Details { get; set; } = new();

    [StringLength(1000)]
    public string? Note { get; set; }
}
