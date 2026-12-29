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
