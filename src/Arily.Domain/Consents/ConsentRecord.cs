using System;
using System.Linq.Expressions;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Consents;

/// <summary>
/// Consent của nông dân cho một (mục đích, kênh) (P1-09 §4.2). Chủ yếu chỉ thêm: rút = đặt WithdrawnAt trên bản đang hiệu lực;
/// muốn gửi lại sau khi rút thì thêm bản ghi mới (AC-05). Tối đa một bản hiệu lực cho mỗi (nông dân, mục đích, kênh).
/// Không xoá mềm: đây là chứng cứ.
/// </summary>
public class ConsentRecord : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int EvidenceBlobNameMaxLength = 200;
    public const int EvidenceNoteMaxLength = 300;

    public Guid? TenantId { get; private set; }
    public Guid FarmerId { get; private set; }
    public ConsentPurpose Purpose { get; private set; }
    public ConsentChannel Channel { get; private set; }
    public Guid PolicyVersionId { get; private set; }
    public ConsentCollectedVia CollectedVia { get; private set; }

    /// <summary>Giờ nông dân đồng ý (có thể trước giờ nhập, giờ nhập là RecordedAt).</summary>
    public DateTime GrantedAt { get; private set; }

    public DateTime RecordedAt { get; private set; }
    public Guid? RecordedByUserId { get; private set; }
    public string? EvidenceBlobName { get; private set; }
    public string? EvidenceNote { get; private set; }
    public DateTime? WithdrawnAt { get; private set; }
    public ConsentCollectedVia? WithdrawnVia { get; private set; }
    public Guid? WithdrawnByUserId { get; private set; }
    public DateTime? ExpiresAt { get; private set; }
    public Guid ClientRequestId { get; private set; }

    protected ConsentRecord() { }

    private ConsentRecord(Guid id) : base(id) { }

    /// <summary>Hiệu lực: chưa rút và chưa hết hạn.</summary>
    public static Expression<Func<ConsentRecord, bool>> IsValidAt(DateTime now)
        => x => x.WithdrawnAt == null && (x.ExpiresAt == null || x.ExpiresAt > now);

    public bool IsValid(DateTime now)
        => WithdrawnAt == null && (ExpiresAt == null || ExpiresAt > now);

    public static ConsentRecord Create(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        ConsentPurpose purpose,
        ConsentChannel channel,
        Guid policyVersionId,
        ConsentCollectedVia collectedVia,
        DateTime grantedAt,
        DateTime recordedAt,
        Guid? recordedByUserId,
        string? evidenceBlobName,
        string? evidenceNote,
        DateTime? expiresAt,
        Guid clientRequestId)
    {
        return new ConsentRecord(id)
        {
            TenantId = tenantId,
            FarmerId = farmerId,
            Purpose = purpose,
            Channel = channel,
            PolicyVersionId = policyVersionId,
            CollectedVia = collectedVia,
            GrantedAt = grantedAt,
            RecordedAt = recordedAt,
            RecordedByUserId = recordedByUserId,
            EvidenceBlobName = Normalize(evidenceBlobName, EvidenceBlobNameMaxLength, ArilyDomainErrorCodes.ConsentEvidenceTooLong),
            EvidenceNote = Normalize(evidenceNote, EvidenceNoteMaxLength, ArilyDomainErrorCodes.ConsentEvidenceTooLong),
            ExpiresAt = expiresAt,
            ClientRequestId = clientRequestId
        };
    }

    /// <summary>Rút consent. Đã rút rồi thì không đổi gì (giữ thời điểm rút đầu tiên). Trả true nếu vừa đổi.</summary>
    public bool Withdraw(DateTime now, ConsentCollectedVia via, Guid? userId)
    {
        if (WithdrawnAt != null)
            return false;

        WithdrawnAt = now;
        WithdrawnVia = via;
        WithdrawnByUserId = userId;
        return true;
    }

    /// <summary>Xoá ghi chú bằng chứng (văn bản tự do, có thể chứa thông tin cá nhân) khi ẩn danh hoá.</summary>
    public void ClearEvidenceNote() => EvidenceNote = null;

    /// <summary>Bỏ tham chiếu tới tệp bằng chứng khi ẩn danh hoá (nơi gọi chịu trách nhiệm xoá tệp nếu có).</summary>
    public void ClearEvidenceBlobName() => EvidenceBlobName = null;

    public bool HasEvidence => !string.IsNullOrWhiteSpace(EvidenceBlobName) || !string.IsNullOrWhiteSpace(EvidenceNote);

    private static string? Normalize(string? value, int maxLength, string errorCode)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new BusinessException(errorCode);
        return trimmed;
    }
}
