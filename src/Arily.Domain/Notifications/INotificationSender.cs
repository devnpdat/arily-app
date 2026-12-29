using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;

namespace Arily.Notifications;

public record NotificationMessage(
    Guid OutboxId,
    string RecipientE164,
    string TemplateCode,
    int TemplateVersion,
    IReadOnlyDictionary<string, string> Params,
    string IdempotencyKey);

public record SendResult(
    bool Success,
    NotificationFailureKind Failure,
    string? ProviderMessageId,
    string? ProviderCode,
    string? ProviderMessage,
    TimeSpan? RetryAfter)
{
    public static SendResult Ok(string? providerMessageId = null, string? providerCode = null)
        => new(true, NotificationFailureKind.None, providerMessageId, providerCode, null, null);

    public static SendResult Fail(NotificationFailureKind kind, string? providerCode = null, string? providerMessage = null, TimeSpan? retryAfter = null)
        => new(false, kind, null, providerCode, providerMessage, retryAfter);
}

/// <summary>Kênh gửi. KHÔNG ném lỗi nghiệp vụ: mọi kết quả trả qua <see cref="SendResult"/> (P1-01 §4.3).</summary>
public interface INotificationSender
{
    NotificationChannel Channel { get; }

    /// <summary>Đủ cấu hình để gửi cho tenant này chưa?</summary>
    Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default);

    Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default);
}

public interface INotificationSenderResolver
{
    /// <summary>Trả null nếu chưa có hiện thực cho kênh.</summary>
    INotificationSender? Resolve(NotificationChannel channel);
}
