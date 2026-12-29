using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Notifications;

/// <summary>Nhật ký mỗi lần thử gửi (P1-01 §3.3). Chỉ thêm, không sửa.</summary>
public class NotificationLog : CreationAuditedEntity<Guid>, IMultiTenant
{
    public const int ProviderCodeMaxLength = 50;
    public const int ProviderMessageMaxLength = 500;

    public Guid? TenantId { get; private set; }
    public Guid OutboxId { get; private set; }
    public int AttemptNo { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public NotificationLogResult Result { get; private set; }
    public NotificationFailureKind FailureKind { get; private set; }
    public string? ProviderCode { get; private set; }
    public string? ProviderMessage { get; private set; }
    public int LatencyMs { get; private set; }
    public decimal? CostVnd { get; private set; }
    public string RecipientHash { get; private set; } = null!;

    protected NotificationLog() { }

    public NotificationLog(
        Guid id,
        Guid? tenantId,
        Guid outboxId,
        int attemptNo,
        NotificationChannel channel,
        NotificationLogResult result,
        NotificationFailureKind failureKind,
        string? providerCode,
        string? providerMessage,
        int latencyMs,
        string recipientHash) : base(id)
    {
        TenantId = tenantId;
        OutboxId = outboxId;
        AttemptNo = attemptNo;
        Channel = channel;
        Result = result;
        FailureKind = failureKind;
        ProviderCode = Cut(providerCode, ProviderCodeMaxLength);
        ProviderMessage = Cut(providerMessage, ProviderMessageMaxLength);
        LatencyMs = latencyMs;
        RecipientHash = recipientHash;
    }

    private static string? Cut(string? v, int max) => v == null ? null : v.Length <= max ? v : v[..max];
}
