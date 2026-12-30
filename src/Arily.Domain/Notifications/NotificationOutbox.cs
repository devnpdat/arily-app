using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Notifications;

/// <summary>
/// Hàng đợi gửi thông báo (outbox, P1-01 §3.2). Không lưu SĐT thô: chỉ bản mã hoá và HMAC.
/// ConcurrencyStamp của AggregateRoot dùng để "giành" bản ghi (optimistic claim) giữa các worker.
/// </summary>
public class NotificationOutbox : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int IdempotencyKeyMaxLength = 200;
    public const int TemplateCodeMaxLength = 50;
    public const int SubjectTypeMaxLength = 50;
    public const int RecipientHashLength = 64;
    public const int RecipientMaskedMaxLength = 20;
    public const int LastErrorMaxLength = 500;
    public const int ProviderMessageIdMaxLength = 100;
    public const string SubjectWeighingTicket = "WeighingTicket";
    public const string TemplateWeighingTicketV1 = "WEIGHING_TICKET_V1";
    public const string SubjectDebtLink = "DebtLink";
    public const string TemplateDebtLinkV1 = "DEBT_LINK_V1";
    public const string SubjectDisputeResult = "DisputeResult";
    public const string TemplateDisputeResultV1 = "DISPUTE_RESULT_V1";
    public const string SubjectPriceAlert = "PriceAlert";
    public const string TemplatePriceAlertV1 = "PRICE_ALERT_V1";
    public const string SubjectPriceCommitmentSent = "PriceCommitmentSent";
    public const string TemplatePriceCommitmentSentV1 = "PRICE_COMMITMENT_SENT_V1";
    public const string SubjectPriceCommitmentCancelled = "PriceCommitmentCancelled";
    public const string TemplatePriceCommitmentCancelledV1 = "PRICE_COMMITMENT_CANCELLED_V1";
    public const string ScrubbedPayload = "{}";

    public Guid? TenantId { get; private set; }
    public Guid CorrelationId { get; private set; }
    public string IdempotencyKey { get; private set; } = null!;
    public NotificationChannel Channel { get; private set; }
    public string TemplateCode { get; private set; } = null!;
    public int TemplateVersion { get; private set; }
    public string SubjectType { get; private set; } = null!;
    public Guid SubjectId { get; private set; }
    public Guid FarmerId { get; private set; }

    /// <summary>SĐT E.164 đã mã hoá (IStringEncryptionService).</summary>
    public string RecipientEncrypted { get; private set; } = null!;

    /// <summary>HMAC-SHA256 (hex) của SĐT E.164.</summary>
    public string RecipientHash { get; private set; } = null!;

    /// <summary>SĐT đã che (090****123), tính lúc xếp hàng để API không phải giải mã.</summary>
    public string RecipientMasked { get; private set; } = null!;

    /// <summary>Tham số template dạng JSON. Không chứa CCCD, số tài khoản.</summary>
    public string PayloadJson { get; private set; } = "{}";

    public NotificationStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public NotificationFailureKind LastFailureKind { get; private set; }
    public string? LastError { get; private set; }
    public DateTime? SentAt { get; private set; }
    public string? ProviderMessageId { get; private set; }

    protected NotificationOutbox() { }

    private NotificationOutbox(Guid id) : base(id) { }

    public static NotificationOutbox Create(
        Guid id,
        Guid? tenantId,
        Guid correlationId,
        string idempotencyKey,
        NotificationChannel channel,
        string templateCode,
        int templateVersion,
        string subjectType,
        Guid subjectId,
        Guid farmerId,
        string recipientEncrypted,
        string recipientHash,
        string recipientMasked,
        string payloadJson,
        int maxAttempts,
        DateTime nextAttemptAt)
    {
        return new NotificationOutbox(id)
        {
            TenantId = tenantId,
            CorrelationId = correlationId,
            IdempotencyKey = idempotencyKey,
            Channel = channel,
            TemplateCode = templateCode,
            TemplateVersion = templateVersion,
            SubjectType = subjectType,
            SubjectId = subjectId,
            FarmerId = farmerId,
            RecipientEncrypted = recipientEncrypted,
            RecipientHash = recipientHash,
            RecipientMasked = recipientMasked,
            PayloadJson = payloadJson,
            Status = NotificationStatus.Pending,
            MaxAttempts = maxAttempts,
            NextAttemptAt = nextAttemptAt
        };
    }

    /// <summary>Giành bản ghi để gửi. Gọi UpdateAsync ngay sau đó; worker khác sẽ dính AbpDbConcurrencyException.</summary>
    public void Claim(DateTime now, TimeSpan lockDuration)
    {
        Status = NotificationStatus.Sending;
        LockedUntil = now.Add(lockDuration);
    }

    public void MarkSent(DateTime now, string? providerMessageId)
    {
        Status = NotificationStatus.Sent;
        AttemptCount++;
        SentAt = now;
        LockedUntil = null;
        ProviderMessageId = Truncate(providerMessageId, ProviderMessageIdMaxLength);
        LastFailureKind = NotificationFailureKind.None;
        LastError = null;
    }

    /// <summary>Lỗi tạm thời, còn lượt thử: về Pending và hẹn lần sau.</summary>
    public void ScheduleRetry(DateTime nextAttemptAt, NotificationFailureKind kind, string? error)
    {
        Status = NotificationStatus.Pending;
        AttemptCount++;
        NextAttemptAt = nextAttemptAt;
        LockedUntil = null;
        LastFailureKind = kind;
        LastError = Truncate(error, LastErrorMaxLength);
    }

    /// <summary>Hết lượt hoặc lỗi vĩnh viễn: Failed (chờ chuyển kênh) hoặc DeadLetter.</summary>
    public void MarkFailed(NotificationFailureKind kind, string? error, bool countAttempt, bool deadLetter)
    {
        Status = deadLetter ? NotificationStatus.DeadLetter : NotificationStatus.Failed;
        if (countAttempt)
            AttemptCount++;
        LockedUntil = null;
        LastFailureKind = kind;
        LastError = Truncate(error, LastErrorMaxLength);
    }

    public void MarkDeadLetter()
    {
        Status = NotificationStatus.DeadLetter;
    }

    public void Cancel(NotificationFailureKind kind, string? reason)
    {
        Status = NotificationStatus.Cancelled;
        LockedUntil = null;
        LastFailureKind = kind;
        LastError = Truncate(reason, LastErrorMaxLength);
    }

    /// <summary>Kẹt ở Sending quá LockedUntil: trả về Pending (có thể đã gửi trùng). Tính 1 lượt thử để không lặp vô hạn.</summary>
    public void ReleaseStuck(DateTime now)
    {
        Status = NotificationStatus.Pending;
        AttemptCount++;
        LockedUntil = null;
        NextAttemptAt = now;
    }

    /// <summary>
    /// Dời lần gửi tới <paramref name="at"/> (giờ yên lặng). Không phải một lần thử: không tăng AttemptCount, không ghi lỗi.
    /// Về Pending và nhả lock.
    /// </summary>
    public void DeferUntil(DateTime at)
    {
        if (Status != NotificationStatus.Pending && Status != NotificationStatus.Sending)
            throw new InvalidOperationException($"Không thể dời outbox ở trạng thái {Status}.");

        Status = NotificationStatus.Pending;
        NextAttemptAt = at;
        LockedUntil = null;
    }

    /// <summary>Payload chứa URL kèm token xem công nợ (bí mật dùng được đến khi link hết hạn).</summary>
    public bool HasSecretPayload => SubjectType == SubjectDebtLink || SubjectType == SubjectPriceCommitmentSent;

    /// <summary>Tin giá hẹn: không in giấy, mẫu ZNS đọc từ cấu hình Zalo:Templates:* thay vì cột của tenant.</summary>
    public bool IsPriceCommitment => SubjectType == SubjectPriceCommitmentSent || SubjectType == SubjectPriceCommitmentCancelled;

    /// <summary>
    /// Xoá URL/token khỏi payload khi outbox không còn cần gửi (đã gửi, hủy, hết kênh). Lý do: token là bí mật
    /// còn hiệu lực, DB chỉ nên giữ hash (P1-02). Dùng "{}" thay vì null vì cột PayloadJson không nullable và vẫn là JSON hợp lệ.
    /// </summary>
    public void ScrubPayload()
    {
        if (HasSecretPayload)
            PayloadJson = ScrubbedPayload;
    }

    public const string AnonymizedRecipientHash = "anonymized";
    public const string AnonymizedRecipientMasked = "***";

    /// <summary>
    /// Ẩn danh hoá người nhận khi chủ thể dữ liệu yêu cầu: xoá SĐT mã hoá, hash và bản che.
    /// Các cột này bắt buộc nên dùng chuỗi cố định thay vì null. Trạng thái và thời gian gửi giữ nguyên.
    /// </summary>
    public void AnonymizeRecipient()
    {
        RecipientEncrypted = "";
        RecipientHash = AnonymizedRecipientHash;
        RecipientMasked = AnonymizedRecipientMasked;
    }

    private static string? Truncate(string? value, int max)
        => value == null ? null : value.Length <= max ? value : value[..max];
}
