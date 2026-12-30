using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Arily.DataSubjects;

/// <summary>
/// Nhật ký một yêu cầu của chủ thể dữ liệu (xuất hoặc ẩn danh hoá), P2-08. Chỉ ghi ai, lúc nào, loại gì và lý do.
/// KHÔNG lưu nội dung đã xuất. Không xoá mềm, không sửa sau khi ghi: đây là chứng cứ tuân thủ.
/// </summary>
public class DataSubjectRequest : Entity<Guid>, IMultiTenant
{
    public const int NoteMaxLength = 500;

    public Guid? TenantId { get; private set; }
    public Guid FarmerId { get; private set; }
    public DataSubjectRequestType Type { get; private set; }
    public Guid? RequestedBy { get; private set; }
    public DateTime RequestedAt { get; private set; }
    public string? Note { get; private set; }

    protected DataSubjectRequest() { }

    public DataSubjectRequest(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        DataSubjectRequestType type,
        Guid? requestedBy,
        DateTime requestedAt,
        string? note) : base(id)
    {
        TenantId = tenantId;
        FarmerId = farmerId;
        Type = type;
        RequestedBy = requestedBy;
        RequestedAt = requestedAt;
        Note = string.IsNullOrWhiteSpace(note)
            ? null
            : (note.Trim().Length <= NoteMaxLength ? note.Trim() : note.Trim()[..NoteMaxLength]);
    }
}
