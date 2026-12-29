using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>Tạm ứng tiền cho nông dân</summary>
public class PurchaseAdvance : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public Guid FarmerId { get; set; }
    public decimal Amount { get; private set; }

    public PaymentMethod PaymentMethod { get; set; }

    public DateTime AdvancedAt { get; set; }
    public string? Note { get; set; }

    /// <summary>Khoá idempotency do client (mobile) sinh; gửi lại cùng giá trị thì không tạo bản ghi mới.</summary>
    public string? ClientRequestId { get; set; }

    protected PurchaseAdvance() { }

    public PurchaseAdvance(Guid id, Guid? tenantId, Guid purchaseOrderId, Guid farmerId, decimal amount, PaymentMethod paymentMethod, DateTime advancedAt) : base(id)
    {
        TenantId = tenantId;
        PurchaseOrderId = purchaseOrderId;
        FarmerId = farmerId;
        SetAmount(amount);
        PaymentMethod = paymentMethod;
        AdvancedAt = advancedAt;
    }

    /// <summary>Đặt số tiền tạm ứng: không âm, làm tròn về đồng.</summary>
    public void SetAmount(decimal amount)
    {
        if (amount < 0)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseAdvanceAmountMustNotBeNegative);

        Amount = VndMoney.Round(amount);
    }
}
