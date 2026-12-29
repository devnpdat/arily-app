using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Finance.FarmerPayments;

public class CreateFarmerPaymentDto
{
    [Required]
    public Guid FarmerId { get; set; }

    public Guid? PurchaseOrderId { get; set; }

    [Required]
    [Range(0.01, 1000000000)]
    public decimal Amount { get; set; }

    [Required]
    [EnumDataType(typeof(PaymentMethod))]
    public PaymentMethod PaymentMethod { get; set; }

    [Required]
    public DateTime PaidAt { get; set; }

    [StringLength(100)]
    public string? BankReference { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    /// <summary>Khoá idempotency (mobile offline gửi lại request).</summary>
    [StringLength(64)]
    public string? ClientRequestId { get; set; }
}
