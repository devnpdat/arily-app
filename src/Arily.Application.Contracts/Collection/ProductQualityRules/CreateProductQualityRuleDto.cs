using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Collection.ProductQualityRules;

public class CreateProductQualityRuleDto
{
    [Required]
    public Guid ProductId { get; set; }

    public bool UsesQualityDeduction { get; set; }

    /// <summary>Chỉ hỗ trợ Formula; Table bị từ chối.</summary>
    public MoistureMode MoistureMode { get; set; } = MoistureMode.Formula;

    [Range(0, 99.99)]
    public decimal StandardMoisturePercent { get; set; }

    [Range(0, 100)]
    public decimal MoistureExemptThresholdPercent { get; set; }

    [Range(0, 100)]
    public decimal? WarnImpurityPercent { get; set; }

    [Range(0, 100)]
    public decimal? WarnMoisturePercent { get; set; }
}
