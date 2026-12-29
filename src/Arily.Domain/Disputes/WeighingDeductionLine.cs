using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Disputes;

/// <summary>Dòng trừ trên phiếu cân (bì, tạp chất, độ ẩm, hao hụt, khác). Mỗi phiếu có nhiều dòng.</summary>
public class WeighingDeductionLine : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int NoteMaxLength = 200;
    public const int OtherNoteMinLength = 5;

    public Guid? TenantId { get; set; }
    public Guid WeighingTicketId { get; private set; }
    public DeductionType Type { get; private set; }
    public Guid ReasonId { get; private set; }

    /// <summary>Snapshot mã lý do tại thời điểm tạo.</summary>
    public string ReasonCode { get; private set; } = null!;

    public decimal QuantityKg { get; private set; }
    public decimal? Percent { get; private set; }

    /// <summary>Tiền trừ (VND, đã làm tròn), 0 nếu chỉ trừ khối lượng.</summary>
    public decimal Amount { get; private set; }

    public string? Note { get; private set; }
    public DeductionLineSource Source { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    protected WeighingDeductionLine() { }

    public WeighingDeductionLine(
        Guid id,
        Guid? tenantId,
        Guid weighingTicketId,
        DeductionReason reason,
        decimal quantityKg,
        decimal? percent,
        decimal amount,
        string? note,
        DeductionLineSource source,
        Guid? createdByUserId) : base(id)
    {
        Check.NotNull(reason, nameof(reason));

        if (!reason.IsActive)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionReasonInvalid);

        if (quantityKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionLineQuantityInvalid);
        if (percent is < 0 or > 100)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionLinePercentInvalid);
        if (amount < 0)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionLineAmountInvalid);

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote != null && trimmedNote.Length > NoteMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionLineNoteTooLong);
        if (reason.IsOther && (trimmedNote == null || trimmedNote.Length < OtherNoteMinLength))
            throw new BusinessException(ArilyDomainErrorCodes.DeductionOtherNoteTooShort);

        TenantId = tenantId;
        WeighingTicketId = weighingTicketId;
        Type = reason.Type;
        ReasonId = reason.Id;
        ReasonCode = reason.Code;
        QuantityKg = Math.Round(quantityKg, 3, MidpointRounding.AwayFromZero);
        Percent = percent;
        Amount = VndMoney.Round(amount);
        Note = trimmedNote;
        Source = source;
        CreatedByUserId = createdByUserId;
    }
}
