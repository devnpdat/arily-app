namespace Arily.Enums;

public enum NotificationChannel
{
    PrintOnly = 0,
    ZaloZns = 1,
    SmsBrandname = 2
}

public enum NotificationStatus
{
    Pending = 0,
    Sending = 1,
    Sent = 2,
    Failed = 3,
    Cancelled = 4,
    DeadLetter = 5
}

public enum NotificationFailureKind
{
    None = 0,
    Transient = 1,
    Permanent = 2,
    NoConsent = 3,
    InvalidRecipient = 4,
    TemplateRejected = 5,
    QuotaExceeded = 6
}

public enum NotificationLogResult
{
    Success = 0,
    Failed = 1,
    Skipped = 2
}

/// <summary>Kết quả xếp thông báo kết quả khiếu nại (P1-03c). Chỉ Enqueued mới tạo outbox mới.</summary>
public enum DisputeResultEnqueueStatus
{
    Enqueued = 0,
    AlreadyEnqueued = 1,
    NotificationsDisabled = 2,
    /// <summary>Khiếu nại chưa ở trạng thái kết thúc (Resolved).</summary>
    NotResolved = 3,
    NoChannelConsent = 4,
    InvalidPhone = 5
}

/// <summary>Kết quả xếp thông báo link công nợ (P1-02b). Chỉ Enqueued mới tạo outbox mới.</summary>
public enum DebtLinkEnqueueStatus
{
    Enqueued = 0,
    AlreadyEnqueued = 1,
    NotificationsDisabled = 2,
    NoDebtViewConsent = 3,
    NoChannelConsent = 4,
    InvalidPhone = 7,
    /// <summary>Gọi lại idempotent nên không còn token để gửi.</summary>
    TokenNotAvailable = 5,
    /// <summary>App:FarmerPortalUrl chưa là URL tuyệt đối: không gửi link tương đối cho nông dân.</summary>
    LinkBaseUrlNotConfigured = 6
}

/// <summary>Trạng thái token Zalo OA của tenant. NeedsReconnect: refresh hỏng/hết hạn, cần uỷ quyền lại.</summary>
public enum ZnsTokenStatus
{
    Ok = 0,
    NeedsReconnect = 1
}
