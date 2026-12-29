using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Disputes;

/// <summary>Danh mục lý do trừ (theo tenant). Không sửa mã đã dùng; chỉ tắt IsActive.</summary>
public class DeductionReason : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 100;
    public const int ExplainTemplateMaxLength = 200;

    public Guid? TenantId { get; set; }
    public string Code { get; private set; } = null!;
    public DeductionType Type { get; set; }
    public string Name { get; set; } = null!;
    public string? ExplainTemplate { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    protected DeductionReason() { }

    public DeductionReason(
        Guid id,
        Guid? tenantId,
        string code,
        DeductionType type,
        string name,
        string? explainTemplate,
        int sortOrder) : base(id)
    {
        TenantId = tenantId;
        Code = code;
        Type = type;
        Name = name;
        ExplainTemplate = explainTemplate;
        SortOrder = sortOrder;
        IsActive = true;
    }

    /// <summary>Lý do "Khác": bắt buộc ghi chú khi dùng.</summary>
    public bool IsOther => Type == DeductionType.Other;
}
