using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Disputes;

/// <summary>Nhật ký khiếu nại. Chỉ thêm, không sửa/xoá. Ghi chú không được ghi ra log ứng dụng.</summary>
public class DisputeEvent : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int NoteMaxLength = 1000;

    public Guid? TenantId { get; private set; }
    public Guid DisputeId { get; private set; }
    public DisputeEventType EventType { get; private set; }
    public DisputeActorType ActorType { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public DisputeStatus? FromStatus { get; private set; }
    public DisputeStatus? ToStatus { get; private set; }
    public string? Note { get; private set; }

    protected DisputeEvent() { }

    public DisputeEvent(
        Guid id,
        Guid? tenantId,
        Guid disputeId,
        DisputeEventType eventType,
        DisputeActorType actorType,
        Guid? actorUserId,
        DisputeStatus? fromStatus,
        DisputeStatus? toStatus,
        string? note) : base(id)
    {
        TenantId = tenantId;
        DisputeId = disputeId;
        EventType = eventType;
        ActorType = actorType;
        ActorUserId = actorUserId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Note = note;
    }

    /// <summary>P2-08: xoá ghi chú do nông dân nhập (vd lý do mở lại) khi ẩn danh hoá. Các trường khác giữ nguyên.</summary>
    public void ClearNote() => Note = null;
}
