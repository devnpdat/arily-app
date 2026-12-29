using System;
using System.ComponentModel.DataAnnotations;

namespace Arily.Scales;

/// <summary>Cập nhật cân. Không đổi Code; muốn ngừng dùng thì gọi Deactivate.</summary>
public class UpdateScaleDto
{
    [Required]
    [StringLength(128)]
    public string Name { get; set; } = null!;

    [StringLength(64)]
    public string? SerialNumber { get; set; }

    [Range(0.001, 10000000)]
    public decimal MaxCapacityKg { get; set; }

    [Range(0.0001, 10000000)]
    public decimal? DivisionKg { get; set; }

    [StringLength(64)]
    public string? VerificationCertificateNo { get; set; }

    public DateOnly? VerifiedAt { get; set; }

    public DateOnly? VerificationExpiresAt { get; set; }
}
