using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Consents;

public class ConsentDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public ConsentPurpose Purpose { get; set; }
    public ConsentChannel Channel { get; set; }
    public Guid PolicyVersionId { get; set; }
    public ConsentCollectedVia CollectedVia { get; set; }
    public DateTime GrantedAt { get; set; }
    public DateTime RecordedAt { get; set; }
    public Guid? RecordedByUserId { get; set; }
    public string? EvidenceBlobName { get; set; }
    public string? EvidenceNote { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public ConsentCollectedVia? WithdrawnVia { get; set; }
    public Guid? WithdrawnByUserId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public bool IsEffective { get; set; }
}

public class GrantConsentInput
{
    [Required]
    public ConsentPurpose Purpose { get; set; }

    [Required]
    public ConsentChannel Channel { get; set; }

    [Required]
    public ConsentCollectedVia CollectedVia { get; set; }

    /// <summary>Giờ nông dân đồng ý; bỏ trống = giờ hiện tại.</summary>
    public DateTime? GrantedAt { get; set; }

    [StringLength(200)] // = ConsentRecord.EvidenceBlobNameMaxLength
    public string? EvidenceBlobName { get; set; }

    [StringLength(300)] // = ConsentRecord.EvidenceNoteMaxLength
    public string? EvidenceNote { get; set; }

    public DateTime? ExpiresAt { get; set; }

    /// <summary>Khoá idempotent do client sinh.</summary>
    [Required]
    public Guid ClientRequestId { get; set; }
}

public class RevokeConsentInput
{
    [Required]
    public ConsentCollectedVia Via { get; set; }
}

public class PrivacyPolicyVersionDto
{
    public Guid Id { get; set; }
    public int VersionNo { get; set; }
    public string Title { get; set; } = null!;
    public string ContentHash { get; set; } = null!;
    public string ContentText { get; set; } = null!;
    public string? PurposesJson { get; set; }
    public DateTime? PublishedAt { get; set; }
    public bool IsCurrent { get; set; }
}

public class CreatePrivacyPolicyVersionInput
{
    [Required]
    [StringLength(200)] // = PrivacyPolicyVersion.TitleMaxLength
    public string Title { get; set; } = null!;

    [Required]
    [StringLength(20000)] // = PrivacyPolicyVersion.ContentTextMaxLength
    public string ContentText { get; set; } = null!;

    [StringLength(4000)] // = PrivacyPolicyVersion.PurposesJsonMaxLength
    public string? PurposesJson { get; set; }
}
