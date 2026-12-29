using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>Quy tắc trừ tạp chất / độ ẩm theo sản phẩm (mỗi sản phẩm tối đa 1 quy tắc trong một tenant).</summary>
public class ProductQualityRule : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public Guid ProductId { get; private set; }

    /// <summary>Bật trừ tạp chất / độ ẩm cho sản phẩm. Tắt thì Payable = Net.</summary>
    public bool UsesQualityDeduction { get; private set; }

    public MoistureMode MoistureMode { get; private set; } = MoistureMode.Formula;

    /// <summary>Độ ẩm chuẩn (%), do tenant cấu hình, [0, 100).</summary>
    public decimal StandardMoisturePercent { get; private set; }

    /// <summary>Ẩm ≤ chuẩn + ngưỡng này thì không trừ ẩm (%).</summary>
    public decimal MoistureExemptThresholdPercent { get; private set; }

    /// <summary>Tạp chất vượt mức này (%) thì phiếu cân cần ConfirmOverThreshold.</summary>
    public decimal? WarnImpurityPercent { get; private set; }

    /// <summary>Độ ẩm vượt mức này (%) thì phiếu cân cần ConfirmOverThreshold.</summary>
    public decimal? WarnMoisturePercent { get; private set; }

    protected ProductQualityRule() { }

    public ProductQualityRule(
        Guid id,
        Guid? tenantId,
        Guid productId,
        bool usesQualityDeduction,
        decimal standardMoisturePercent,
        decimal moistureExemptThresholdPercent,
        decimal? warnImpurityPercent,
        decimal? warnMoisturePercent,
        MoistureMode moistureMode = MoistureMode.Formula) : base(id)
    {
        TenantId = tenantId;
        ProductId = productId;
        Update(usesQualityDeduction, standardMoisturePercent, moistureExemptThresholdPercent,
            warnImpurityPercent, warnMoisturePercent, moistureMode);
    }

    public void Update(
        bool usesQualityDeduction,
        decimal standardMoisturePercent,
        decimal moistureExemptThresholdPercent,
        decimal? warnImpurityPercent,
        decimal? warnMoisturePercent,
        MoistureMode moistureMode = MoistureMode.Formula)
    {
        if (moistureMode != MoistureMode.Formula)
            throw new BusinessException(ArilyDomainErrorCodes.QualityMoistureModeNotSupported);

        if (standardMoisturePercent < 0m || standardMoisturePercent >= 100m
            || moistureExemptThresholdPercent < 0m || moistureExemptThresholdPercent > 100m
            || (warnImpurityPercent.HasValue && (warnImpurityPercent.Value < 0m || warnImpurityPercent.Value > 100m))
            || (warnMoisturePercent.HasValue && (warnMoisturePercent.Value < 0m || warnMoisturePercent.Value > 100m)))
        {
            throw new BusinessException(ArilyDomainErrorCodes.QualityRuleInvalid);
        }

        UsesQualityDeduction = usesQualityDeduction;
        MoistureMode = moistureMode;
        StandardMoisturePercent = standardMoisturePercent;
        MoistureExemptThresholdPercent = moistureExemptThresholdPercent;
        WarnImpurityPercent = warnImpurityPercent;
        WarnMoisturePercent = warnMoisturePercent;
    }

    public QualityRuleParameters ToParameters() => new(
        UsesQualityDeduction,
        MoistureMode,
        StandardMoisturePercent,
        MoistureExemptThresholdPercent,
        WarnImpurityPercent,
        WarnMoisturePercent);
}
