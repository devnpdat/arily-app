using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Collection.PurchaseAdvances;

public class CreatePurchaseAdvanceDto
{
    [Required]
    public Guid PurchaseOrderId { get; set; }

    [Required]
    public Guid FarmerId { get; set; }

    [Required]
    [Range(0.01, 1000000000)]
    public decimal Amount { get; set; }

    [Required]
    [EnumDataType(typeof(PaymentMethod))]
    public PaymentMethod PaymentMethod { get; set; }

    [Required]
    public DateTime AdvancedAt { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    /// <summary>Khoá idempotency (mobile offline gửi lại request).</summary>
    [StringLength(64)]
    public string? ClientRequestId { get; set; }
}
