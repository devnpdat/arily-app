using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>P3-05: ảnh hoặc ghi âm đính kèm một dòng nhật ký. Tệp nằm ở <c>IFarmerMediaStore</c>, bảng này chỉ giữ khoá lưu trữ.</summary>
public class FarmingDiaryAttachment : CreationAuditedEntity<Guid>, IMultiTenant
{
    public const int StorageKeyMaxLength = 64;
    public const int ContentTypeMaxLength = 100;
    public const int Sha256Length = 64;
    public const int TranscriptMaxLength = 4000;

    public Guid? TenantId { get; set; }

    public Guid EntryId { get; private set; }
    public Guid FarmerId { get; private set; }
    public FarmingDiaryAttachmentKind Kind { get; private set; }

    /// <summary>Khoá do server sinh (Guid dạng N), không lấy từ tên tệp upload.</summary>
    public string StorageKey { get; private set; } = default!;

    public string ContentType { get; private set; } = default!;
    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 dạng hex thường (64 ký tự).</summary>
    public string Sha256 { get; private set; } = default!;

    /// <summary>Để trống; dành cho bước chuyển giọng nói thành chữ về sau.</summary>
    public string? Transcript { get; private set; }

    protected FarmingDiaryAttachment() { }

    public FarmingDiaryAttachment(
        Guid id,
        Guid? tenantId,
        Guid entryId,
        Guid farmerId,
        FarmingDiaryAttachmentKind kind,
        string storageKey,
        string contentType,
        long sizeBytes,
        string sha256) : base(id)
    {
        TenantId = tenantId;
        EntryId = entryId;
        FarmerId = farmerId;
        Kind = kind;
        StorageKey = storageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
    }
}
