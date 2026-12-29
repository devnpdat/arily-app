using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.FarmerLinks;

/// <summary>
/// Link bí mật cho nông dân xem công nợ (P1-02). Chỉ lưu SHA-256 của secret, không bao giờ lưu secret.
/// </summary>
public class FarmerAccessLink : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int TokenHashLength = 64;
    public const int TokenPrefixLength = 6;
    public const int RevokeReasonMaxLength = 256;
    public const int DefaultValidDays = 7;
    public const int MaxValidDays = 30;

    public Guid? TenantId { get; private set; }
    public Guid FarmerId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public string TokenPrefix { get; private set; } = null!;
    public FarmerLinkScope Scope { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public Guid? RevokedByUserId { get; private set; }
    public string? RevokeReason { get; private set; }
    public Guid? IssuedByUserId { get; private set; }
    public int AccessCount { get; private set; }
    public DateTime? LastAccessAt { get; private set; }
    public Guid ClientRequestId { get; private set; }

    protected FarmerAccessLink()
    {
    }

    private FarmerAccessLink(Guid id) : base(id)
    {
    }

    public static FarmerAccessLink Create(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        string tokenHash,
        string tokenPrefix,
        FarmerLinkScope scope,
        DateTime expiresAt,
        Guid? issuedByUserId,
        Guid clientRequestId)
    {
        return new FarmerAccessLink(id)
        {
            TenantId = tenantId,
            FarmerId = farmerId,
            TokenHash = tokenHash,
            TokenPrefix = tokenPrefix,
            Scope = scope,
            ExpiresAt = expiresAt,
            IssuedByUserId = issuedByUserId,
            ClientRequestId = clientRequestId
        };
    }

    public bool IsRevoked => RevokedAt != null;

    public bool IsExpiredAt(DateTime now) => ExpiresAt <= now;

    /// <summary>Thu hồi. Trả false nếu đã thu hồi từ trước (giữ nguyên thông tin lần đầu).</summary>
    public bool Revoke(DateTime now, Guid? byUserId, string? reason)
    {
        if (RevokedAt != null)
            return false;
        RevokedAt = now;
        RevokedByUserId = byUserId;
        RevokeReason = reason?.Length > RevokeReasonMaxLength ? reason[..RevokeReasonMaxLength] : reason;
        return true;
    }

    public void RecordAccess(DateTime now)
    {
        AccessCount++;
        LastAccessAt = now;
    }
}
