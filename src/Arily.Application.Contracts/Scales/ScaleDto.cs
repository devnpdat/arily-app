using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Scales;

public class ScaleDto : FullAuditedEntityDto<Guid>
{
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? SerialNumber { get; set; }
    public decimal MaxCapacityKg { get; set; }
    public decimal? DivisionKg { get; set; }
    public string? VerificationCertificateNo { get; set; }
    public DateOnly? VerifiedAt { get; set; }
    public DateOnly? VerificationExpiresAt { get; set; }
    public bool IsActive { get; set; }

    /// <summary>Tình trạng kiểm định tính theo ngày hiện tại (giờ Việt Nam).</summary>
    public ScaleVerificationStatus VerificationStatus { get; set; }
}
