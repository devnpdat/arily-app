using System;
using System.ComponentModel.DataAnnotations;

namespace Arily.Scales;

public class CreateScaleDto
{
    [Required]
    [StringLength(32)]
    public string Code { get; set; } = null!;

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
