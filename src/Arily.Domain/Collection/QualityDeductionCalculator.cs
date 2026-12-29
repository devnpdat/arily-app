using System;
using Arily.Enums;
using Volo.Abp;

namespace Arily.Collection;

/// <summary>Tham số quy tắc chất lượng của một sản phẩm (giá trị thuần, không phụ thuộc DB).</summary>
public readonly record struct QualityRuleParameters(
    bool UsesQualityDeduction,
    MoistureMode MoistureMode,
    decimal StandardMoisturePercent,
    decimal MoistureExemptThresholdPercent,
    decimal? WarnImpurityPercent,
    decimal? WarnMoisturePercent);

/// <summary>Kết quả trừ tạp chất / độ ẩm. Khoản trừ và Payable đã làm tròn 3 chữ số.</summary>
public sealed record QualityResult(
    decimal NetWeightKg,
    decimal ImpurityKg,
    decimal MoistureKg,
    decimal PayableWeightKg,
    bool ExceedsImpurityWarning,
    bool ExceedsMoistureWarning,
    decimal? StandardMoisturePercent,
    decimal? MoistureExemptThresholdPercent)
{
    public bool ExceedsWarning => ExceedsImpurityWarning || ExceedsMoistureWarning;
}

/// <summary>
/// Tính khối lượng thanh toán sau khi trừ tạp chất rồi độ ẩm (chế độ Formula). Lớp thuần, không truy cập DB.
/// ImpurityKg = Net × tạp%/100. Sau tạp = Net − ImpurityKg.
/// Ẩm &gt; chuẩn + ngưỡng miễn trừ: MoistureKg = SauTạp × (ẩm − chuẩn)/(100 − chuẩn), ngược lại 0 (không cộng bù khi khô hơn chuẩn).
/// Payable = Net − ImpurityKg − MoistureKg. Mỗi khoản kg làm tròn 3 chữ số, MidpointRounding.AwayFromZero.
/// </summary>
public static class QualityDeductionCalculator
{
    public const int KgDecimals = 3;

    public static decimal RoundKg(decimal kg) => Math.Round(kg, KgDecimals, MidpointRounding.AwayFromZero);

    public static QualityResult Calculate(
        decimal netKg,
        decimal? impurityPercent,
        decimal? moisturePercent,
        QualityRuleParameters? rule)
    {
        ValidatePercent(impurityPercent);
        ValidatePercent(moisturePercent);

        if (netKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.QualityPayableMustBePositive);

        if (rule is not { UsesQualityDeduction: true } r)
            return new QualityResult(netKg, 0m, 0m, netKg, false, false, null, null);

        if (r.MoistureMode != MoistureMode.Formula)
            throw new BusinessException(ArilyDomainErrorCodes.QualityMoistureModeNotSupported);

        var impurity = impurityPercent ?? 0m;
        var moisture = moisturePercent ?? 0m;

        var impurityKg = RoundKg(netKg * impurity / 100m);
        var afterImpurity = netKg - impurityKg;

        var moistureKg = 0m;
        if (moisture > r.StandardMoisturePercent + r.MoistureExemptThresholdPercent)
        {
            moistureKg = RoundKg(afterImpurity * (moisture - r.StandardMoisturePercent) / (100m - r.StandardMoisturePercent));
        }

        var payable = netKg - impurityKg - moistureKg;
        if (payable <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.QualityPayableMustBePositive);

        return new QualityResult(
            netKg,
            impurityKg,
            moistureKg,
            payable,
            r.WarnImpurityPercent.HasValue && impurity > r.WarnImpurityPercent.Value,
            r.WarnMoisturePercent.HasValue && moisture > r.WarnMoisturePercent.Value,
            r.StandardMoisturePercent,
            r.MoistureExemptThresholdPercent);
    }

    private static void ValidatePercent(decimal? percent)
    {
        if (percent.HasValue && (percent.Value < 0m || percent.Value > 100m))
            throw new BusinessException(ArilyDomainErrorCodes.QualityPercentOutOfRange);
    }
}
