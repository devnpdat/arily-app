using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.PurchaseAdvances;

public class PurchaseAdvanceDto : FullAuditedEntityDto<Guid>
{
    public Guid PurchaseOrderId { get; set; }
    public Guid FarmerId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public DateTime AdvancedAt { get; set; }
    public string? Note { get; set; }
    public string? ClientRequestId { get; set; }
}
