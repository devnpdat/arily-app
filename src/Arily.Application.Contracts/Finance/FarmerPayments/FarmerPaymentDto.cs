using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Finance.FarmerPayments;

public class FarmerPaymentDto : FullAuditedEntityDto<Guid>
{
    public Guid FarmerId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public DateTime PaidAt { get; set; }
    public string? BankReference { get; set; }
    public string? Note { get; set; }
    public string? ClientRequestId { get; set; }
}
