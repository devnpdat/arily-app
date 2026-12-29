using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>Thanh toán tiền cho nông dân (ghi sổ công nợ loại Payment)</summary>
public class FarmerPayment : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxBankReferenceLength = 100;
    public const int MaxNoteLength = 500;

    public Guid? TenantId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid? PurchaseOrderId { get; set; }

    /// <summary>Số tiền (VND, dương, đã làm tròn)</summary>
    public decimal Amount { get; set; }

    public PaymentMethod PaymentMethod { get; set; }
    public DateTime PaidAt { get; set; }

    /// <summary>Mã giao dịch ngân hàng / tham chiếu chuyển khoản</summary>
    public string? BankReference { get; set; }

    public string? Note { get; set; }

    /// <summary>Khoá idempotency do client (mobile) sinh; gửi lại cùng giá trị thì không tạo bản ghi mới.</summary>
    public string? ClientRequestId { get; set; }

    protected FarmerPayment() { }

    public FarmerPayment(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        Guid? purchaseOrderId,
        decimal amount,
        PaymentMethod paymentMethod,
        DateTime paidAt,
        string? bankReference = null,
        string? note = null) : base(id)
    {
        var rounded = VndMoney.Round(amount);
        if (rounded <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentAmountMustBePositive);
        if (bankReference != null && bankReference.Length > MaxBankReferenceLength)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentBankReferenceTooLong);
        if (note != null && note.Length > MaxNoteLength)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentNoteTooLong);

        TenantId = tenantId;
        FarmerId = farmerId;
        PurchaseOrderId = purchaseOrderId;
        Amount = rounded;
        PaymentMethod = paymentMethod;
        PaidAt = paidAt;
        BankReference = bankReference;
        Note = note;
    }
}
