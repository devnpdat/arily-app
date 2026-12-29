using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.ProductQualityRules;

public class ProductQualityRuleDto : FullAuditedEntityDto<Guid>
{
    public Guid ProductId { get; set; }
    public bool UsesQualityDeduction { get; set; }
    public MoistureMode MoistureMode { get; set; }
    public decimal StandardMoisturePercent { get; set; }
    public decimal MoistureExemptThresholdPercent { get; set; }
    public decimal? WarnImpurityPercent { get; set; }
    public decimal? WarnMoisturePercent { get; set; }
}
