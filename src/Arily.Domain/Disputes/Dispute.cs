using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Disputes;

/// <summary>
/// Khiếu nại của nông dân. Vòng đời: Open → InReview → Resolved → (Reopened → InReview, tối đa 1 lần, ≤ 7 ngày) ;
/// Open|InReview → Withdrawn. Mỗi hàm đổi trạng thái trả về <see cref="DisputeEvent"/> để nơi gọi insert (nhật ký bất biến).
/// ConcurrencyStamp có sẵn từ AggregateRoot.
/// </summary>
public class Dispute : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int DisputeNoMaxLength = 30;
    public const int FarmerNoteMaxLength = 500;
    public const int ResolutionNoteMaxLength = 1000;
    public const int ResolutionNoteMinLength = 10;
    public const int ReopenWindowDays = 7;
    public const int MaxReopenCount = 1;

    public Guid? TenantId { get; private set; }
    public string DisputeNo { get; private set; } = null!;
    public Guid FarmerId { get; private set; }
    public DisputeSubjectType SubjectType { get; private set; }
    public Guid SubjectId { get; private set; }
    public Guid? PurchaseOrderId { get; private set; }
    public DisputeReasonQuick QuickReason { get; private set; }

    /// <summary>Có thể chứa dữ liệu cá nhân: không ghi ra log.</summary>
    public string? FarmerNote { get; private set; }

    public DisputeStatus Status { get; private set; }
    public DisputeOutcome Outcome { get; private set; }
    public string? ResolutionNote { get; private set; }
    public Guid? AdjustmentLedgerId { get; private set; }
    public DateTime OpenedAt { get; private set; }
    public DateTime DueAt { get; private set; }
    public DateTime? FirstResponseAt { get; private set; }
    public DateTime? ResolvedAt { get; private set; }
    public Guid? AssignedUserId { get; private set; }
    public bool IsOverdue { get; private set; }
    public short ReopenCount { get; private set; }
    public Guid? SourceLinkId { get; private set; }
    public Guid ClientRequestId { get; private set; }
    public DisputeFarmerFeedback? FarmerFeedback { get; set; }

    /// <summary>ClientRequestId của lần resolve đã áp dụng, để gọi lại cùng khoá thì trả kết quả cũ.</summary>
    public Guid? ResolveClientRequestId { get; private set; }

    protected Dispute() { }

    private Dispute(Guid id) : base(id) { }

    /// <summary>Số khiếu nại còn mở (chưa Resolved/Withdrawn).</summary>
    public static bool IsActiveStatus(DisputeStatus status)
        => status is DisputeStatus.Open or DisputeStatus.InReview or DisputeStatus.Reopened;

    public static Dispute Create(
        Guid id,
        Guid? tenantId,
        string disputeNo,
        Guid farmerId,
        DisputeSubjectType subjectType,
        Guid subjectId,
        Guid? purchaseOrderId,
        DisputeReasonQuick quickReason,
        string? farmerNote,
        DateTime openedAt,
        int slaHours,
        Guid clientRequestId,
        Guid? sourceLinkId,
        DisputeActorType actorType,
        Guid? actorUserId,
        Guid eventId,
        out DisputeEvent createdEvent)
    {
        Check.NotNullOrWhiteSpace(disputeNo, nameof(disputeNo), DisputeNoMaxLength);

        var note = NormalizeNote(farmerNote, FarmerNoteMaxLength);

        var dispute = new Dispute(id)
        {
            TenantId = tenantId,
            DisputeNo = disputeNo,
            FarmerId = farmerId,
            SubjectType = subjectType,
            SubjectId = subjectId,
            PurchaseOrderId = purchaseOrderId,
            QuickReason = quickReason,
            FarmerNote = note,
            Status = DisputeStatus.Open,
            Outcome = DisputeOutcome.None,
            OpenedAt = openedAt,
            DueAt = openedAt.AddHours(NormalizeSla(slaHours)),
            ClientRequestId = clientRequestId,
            SourceLinkId = sourceLinkId
        };

        createdEvent = new DisputeEvent(
            eventId, tenantId, id, DisputeEventType.Created, actorType, actorUserId,
            null, DisputeStatus.Open, null);
        return dispute;
    }

    /// <summary>Nhận xử lý: Open/Reopened → InReview. Đang InReview thì chỉ đổi người xử lý.</summary>
    public DisputeEvent Assign(Guid userId, DateTime now, Guid eventId)
    {
        if (Status is DisputeStatus.Resolved or DisputeStatus.Withdrawn)
            throw InvalidTransition(DisputeStatus.InReview);

        var from = Status;
        AssignedUserId = userId;
        FirstResponseAt ??= now;

        if (from == DisputeStatus.InReview)
            return NewEvent(eventId, DisputeEventType.Assigned, DisputeActorType.User, userId, from, from, null);

        Status = DisputeStatus.InReview;
        return NewEvent(eventId, DisputeEventType.Assigned, DisputeActorType.User, userId, from, Status, null);
    }

    /// <summary>InReview → Resolved. Đóng quá hạn vẫn được, IsOverdue giữ nguyên.</summary>
    public DisputeEvent Resolve(
        DisputeOutcome outcome,
        string? resolutionNote,
        Guid? actorUserId,
        DateTime now,
        Guid? resolveClientRequestId,
        Guid eventId)
    {
        if (Status != DisputeStatus.InReview)
            throw InvalidTransition(DisputeStatus.Resolved);
        if (outcome is not (DisputeOutcome.Accepted or DisputeOutcome.PartiallyAccepted or DisputeOutcome.Rejected))
            throw new BusinessException(ArilyDomainErrorCodes.DisputeOutcomeInvalid);

        var note = resolutionNote?.Trim();
        if (string.IsNullOrEmpty(note) || note.Length < ResolutionNoteMinLength)
            throw new BusinessException(ArilyDomainErrorCodes.DisputeResolutionNoteTooShort);
        if (note.Length > ResolutionNoteMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.DisputeResolutionNoteTooLong);

        var from = Status;
        Status = DisputeStatus.Resolved;
        Outcome = outcome;
        ResolutionNote = note;
        ResolvedAt = now;
        FirstResponseAt ??= now;
        ResolveClientRequestId = resolveClientRequestId;

        return NewEvent(eventId, DisputeEventType.Resolved, DisputeActorType.User, actorUserId, from, Status, null);
    }

    /// <summary>Gắn bút toán điều chỉnh sổ nợ (chỉ gọi 1 lần khi Resolved).</summary>
    public void SetAdjustmentLedger(Guid ledgerId)
    {
        AdjustmentLedgerId = ledgerId;
    }

    /// <summary>Bỏ liên kết bút toán điều chỉnh cũ (sau khi đã đảo sổ) khi Resolve lại sau Reopen.</summary>
    public void ClearAdjustmentLedger()
    {
        AdjustmentLedgerId = null;
    }

    /// <summary>Resolved → Reopened: chỉ trong 7 ngày kể từ ResolvedAt và chưa mở lại lần nào. Đặt lại hạn xử lý.</summary>
    public DisputeEvent Reopen(DisputeActorType actorType, Guid? actorUserId, string? reason, DateTime now, int slaHours, Guid eventId)
    {
        if (Status != DisputeStatus.Resolved || ResolvedAt == null)
            throw InvalidTransition(DisputeStatus.Reopened);
        if (ReopenCount >= MaxReopenCount)
            throw new BusinessException(ArilyDomainErrorCodes.DisputeReopenLimitReached);
        if (now > ResolvedAt.Value.AddDays(ReopenWindowDays))
            throw new BusinessException(ArilyDomainErrorCodes.DisputeReopenWindowExpired);

        var note = NormalizeNote(reason, DisputeEvent.NoteMaxLength);

        var from = Status;
        Status = DisputeStatus.Reopened;
        ReopenCount++;
        Outcome = DisputeOutcome.None;
        DueAt = now.AddHours(NormalizeSla(slaHours));
        IsOverdue = false;

        return NewEvent(eventId, DisputeEventType.Reopened, actorType, actorUserId, from, Status, note);
    }

    /// <summary>Open|InReview → Withdrawn.</summary>
    public DisputeEvent Withdraw(DisputeActorType actorType, Guid? actorUserId, Guid eventId)
    {
        if (Status is not (DisputeStatus.Open or DisputeStatus.InReview))
            throw InvalidTransition(DisputeStatus.Withdrawn);

        var from = Status;
        Status = DisputeStatus.Withdrawn;
        return NewEvent(eventId, DisputeEventType.StatusChanged, actorType, actorUserId, from, Status, null);
    }

    /// <summary>Ghi chú nội bộ, không đổi trạng thái.</summary>
    public DisputeEvent AddNote(string? note, Guid? actorUserId, Guid eventId)
    {
        var text = NormalizeNote(note, DisputeEvent.NoteMaxLength);
        if (text == null)
            throw new BusinessException(ArilyDomainErrorCodes.DisputeNoteRequired);
        return NewEvent(eventId, DisputeEventType.Note, DisputeActorType.User, actorUserId, Status, Status, text);
    }

    /// <summary>
    /// Quá hạn mà chưa Resolved/Withdrawn thì đặt IsOverdue = true (giữ trạng thái). Trả về event Overdue khi vừa đổi, ngược lại null.
    /// </summary>
    public DisputeEvent? MarkOverdue(DateTime now, Guid eventId)
    {
        if (IsOverdue || !IsActiveStatus(Status) || now <= DueAt)
            return null;

        IsOverdue = true;
        return NewEvent(eventId, DisputeEventType.Overdue, DisputeActorType.System, null, Status, Status, null);
    }

    /// <summary>P2-08: xoá lời nhập tự do của nông dân khi ẩn danh hoá. Giữ nguyên trạng thái, kết quả, bút toán.</summary>
    public void ClearFarmerNote()
    {
        FarmerNote = null;
    }

    private DisputeEvent NewEvent(
        Guid eventId,
        DisputeEventType type,
        DisputeActorType actorType,
        Guid? actorUserId,
        DisputeStatus? from,
        DisputeStatus? to,
        string? note)
        => new(eventId, TenantId, Id, type, actorType, actorUserId, from, to, note);

    private BusinessException InvalidTransition(DisputeStatus to)
        => new BusinessException(ArilyDomainErrorCodes.DisputeInvalidStatusTransition)
            .WithData("From", Status)
            .WithData("To", to);

    private static string? NormalizeNote(string? note, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(note))
            return null;
        var trimmed = note.Trim();
        if (trimmed.Length > maxLength)
            throw new BusinessException(ArilyDomainErrorCodes.DisputeNoteTooLong);
        return trimmed;
    }

    private static int NormalizeSla(int slaHours) => slaHours > 0 ? slaHours : 48;
}
