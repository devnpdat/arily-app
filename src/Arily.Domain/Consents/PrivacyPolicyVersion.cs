using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Consents;

/// <summary>
/// Phiên bản văn bản chính sách bảo vệ dữ liệu của tenant (P1-09 §4.3). Mỗi tenant tối đa một bản IsCurrent.
/// Văn bản gốc do luật sư soạn; hệ thống chỉ lưu và băm SHA-256.
/// </summary>
public class PrivacyPolicyVersion : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int TitleMaxLength = 200;
    public const int ContentHashLength = 64;
    public const int ContentTextMaxLength = 20000;
    public const int PurposesJsonMaxLength = 4000;

    public Guid? TenantId { get; private set; }
    public int VersionNo { get; private set; }
    public string Title { get; private set; } = null!;

    /// <summary>SHA-256 (hex) của ContentText.</summary>
    public string ContentHash { get; private set; } = null!;

    public string ContentText { get; private set; } = null!;

    /// <summary>Mục đích kèm văn bản hiển thị (JSON tự do).</summary>
    public string? PurposesJson { get; private set; }

    public DateTime? PublishedAt { get; private set; }
    public bool IsCurrent { get; private set; }

    protected PrivacyPolicyVersion() { }

    public PrivacyPolicyVersion(
        Guid id,
        Guid? tenantId,
        int versionNo,
        string title,
        string contentText,
        string contentHash,
        string? purposesJson) : base(id)
    {
        TenantId = tenantId;
        VersionNo = versionNo;
        Title = Check.NotNullOrWhiteSpace(title, nameof(title), TitleMaxLength);
        ContentText = Check.NotNullOrWhiteSpace(contentText, nameof(contentText), ContentTextMaxLength);
        ContentHash = Check.NotNullOrWhiteSpace(contentHash, nameof(contentHash), ContentHashLength);
        PurposesJson = string.IsNullOrWhiteSpace(purposesJson) ? null : Check.Length(purposesJson, nameof(purposesJson), PurposesJsonMaxLength);
    }

    public void Activate(DateTime now)
    {
        IsCurrent = true;
        PublishedAt ??= now;
    }

    public void Deactivate()
    {
        IsCurrent = false;
    }
}
