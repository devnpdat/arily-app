using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Inventory;

/// <summary>
/// Link công khai truy xuất nguồn gốc của một lô (P3-01), dán dưới dạng QR. Chỉ lưu SHA-256 của token.
/// Mỗi lô tối đa 1 link Active; tạo lại thì link cũ bị thu hồi.
/// </summary>
public class LotTraceLink : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int TokenHashLength = 64;

    public Guid? TenantId { get; private set; }
    public Guid LotId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public LotTraceLinkStatus Status { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    protected LotTraceLink()
    {
    }

    public LotTraceLink(Guid id, Guid? tenantId, Guid lotId, string tokenHash) : base(id)
    {
        TenantId = tenantId;
        LotId = lotId;
        TokenHash = tokenHash;
        Status = LotTraceLinkStatus.Active;
    }

    /// <summary>Thu hồi link. Trả false nếu đã thu hồi từ trước.</summary>
    public bool Revoke(DateTime now)
    {
        if (Status == LotTraceLinkStatus.Revoked)
            return false;
        Status = LotTraceLinkStatus.Revoked;
        RevokedAt = now;
        return true;
    }
}
