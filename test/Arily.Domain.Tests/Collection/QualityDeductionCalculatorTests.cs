using System;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Collection;

public class QualityDeductionCalculatorTests
{
    private static QualityRuleParameters Rule(
        decimal standard = 14m, decimal exempt = 0m, decimal? warnImpurity = null, decimal? warnMoisture = null, bool uses = true) =>
        new(uses, MoistureMode.Formula, standard, exempt, warnImpurity, warnMoisture);

    [Fact]
    public void Paddy_Case_Should_Match_Spec_Example()
    {
        var r = QualityDeductionCalculator.Calculate(1000m, 2m, 18m, Rule());

        r.ImpurityKg.ShouldBe(20.000m);
        r.MoistureKg.ShouldBe(45.581m);
        r.PayableWeightKg.ShouldBe(934.419m);
        VndMoney.Round(r.PayableWeightKg * 7000m).ShouldBe(6_540_933m);
    }

    [Fact]
    public void Coffee_Moisture_Within_Exempt_Threshold_Should_Not_Deduct_Moisture()
    {
        var r = QualityDeductionCalculator.Calculate(500m, 1.5m, 14.8m, Rule(standard: 12.5m, exempt: 2.5m));

        r.ImpurityKg.ShouldBe(7.5m);
        r.MoistureKg.ShouldBe(0m);
        r.PayableWeightKg.ShouldBe(492.5m);
    }

    [Fact]
    public void Moisture_Above_Standard_Plus_Exempt_Should_Deduct_From_Standard()
    {
        // ẩm 15 > 12.5 + 2.5 = 15? Không (bằng ngưỡng) → không trừ; 15.01 thì trừ tính từ chuẩn.
        QualityDeductionCalculator.Calculate(500m, null, 15m, Rule(12.5m, 2.5m)).MoistureKg.ShouldBe(0m);
        QualityDeductionCalculator.Calculate(500m, null, 15.01m, Rule(12.5m, 2.5m)).MoistureKg.ShouldBeGreaterThan(0m);
    }

    [Fact]
    public void Drier_Than_Standard_Should_Not_Add_Back()
    {
        var r = QualityDeductionCalculator.Calculate(1000m, null, 10m, Rule());
        r.MoistureKg.ShouldBe(0m);
        r.PayableWeightKg.ShouldBe(1000m);
    }

    [Fact]
    public void Product_Without_Rule_Or_Disabled_Should_Pay_Net()
    {
        var none = QualityDeductionCalculator.Calculate(800m, 5m, 20m, null);
        none.ImpurityKg.ShouldBe(0m);
        none.MoistureKg.ShouldBe(0m);
        none.PayableWeightKg.ShouldBe(800m);

        var off = QualityDeductionCalculator.Calculate(800m, 5m, 20m, Rule(uses: false));
        off.PayableWeightKg.ShouldBe(800m);
        off.StandardMoisturePercent.ShouldBeNull();
    }

    [Fact]
    public void Zero_Percent_Should_Not_Deduct()
    {
        var r = QualityDeductionCalculator.Calculate(123.456m, 0m, 0m, Rule());
        r.PayableWeightKg.ShouldBe(123.456m);
    }

    [Theory]
    [InlineData(-0.01, null)]
    [InlineData(100.01, null)]
    [InlineData(null, -1.0)]
    [InlineData(null, 100.5)]
    public void Percent_Out_Of_Range_Should_Throw(double? impurity, double? moisture)
    {
        var ex = Should.Throw<BusinessException>(() => QualityDeductionCalculator.Calculate(
            1000m, (decimal?)impurity, (decimal?)moisture, Rule()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityPercentOutOfRange);
    }

    [Fact]
    public void Hundred_Percent_Impurity_Should_Throw_Payable_Not_Positive()
    {
        var ex = Should.Throw<BusinessException>(() => QualityDeductionCalculator.Calculate(1000m, 100m, null, Rule()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityPayableMustBePositive);
    }

    [Fact]
    public void Hundred_Percent_Moisture_Should_Throw_Payable_Not_Positive()
    {
        var ex = Should.Throw<BusinessException>(() => QualityDeductionCalculator.Calculate(1000m, null, 100m, Rule()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityPayableMustBePositive);
    }

    [Fact]
    public void Kg_Rounding_Should_Be_Away_From_Zero_At_Three_Decimals()
    {
        // 1.0005 kg × 50% = 0.50025 → 0.500 ; 0.0005 × ... kiểm tra điểm giữa: 10.001 × 5% = 0.50005 → 0.500; 0.001 × 50% = 0.0005 → 0.001
        var r = QualityDeductionCalculator.Calculate(0.001m * 3m, 50m, null, Rule());
        r.ImpurityKg.ShouldBe(0.002m); // 0.0015 → 0.002 (AwayFromZero)
        QualityDeductionCalculator.RoundKg(0.0005m).ShouldBe(0.001m);
        QualityDeductionCalculator.RoundKg(-0.0005m).ShouldBe(-0.001m);
    }

    [Fact]
    public void Same_Input_Twice_Should_Give_Same_Result()
    {
        var a = QualityDeductionCalculator.Calculate(1234.567m, 1.23m, 17.89m, Rule());
        var b = QualityDeductionCalculator.Calculate(1234.567m, 1.23m, 17.89m, Rule());
        a.ShouldBe(b);
    }

    [Fact]
    public void Over_Warning_Threshold_Should_Be_Flagged()
    {
        var r = QualityDeductionCalculator.Calculate(1000m, 6m, 20m, Rule(warnImpurity: 5m, warnMoisture: 25m));
        r.ExceedsImpurityWarning.ShouldBeTrue();
        r.ExceedsMoistureWarning.ShouldBeFalse();
        r.ExceedsWarning.ShouldBeTrue();
    }

    [Fact]
    public void Table_Mode_Should_Throw_Not_Supported()
    {
        var table = new QualityRuleParameters(true, MoistureMode.Table, 14m, 0m, null, null);
        var ex = Should.Throw<BusinessException>(() => QualityDeductionCalculator.Calculate(1000m, 1m, 18m, table));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityMoistureModeNotSupported);
    }

    [Fact]
    public void SetWeights_After_ApplyQuality_Should_Recompute_Deductions_From_Snapshot()
    {
        var ticket = new WeighingTicket(Guid.NewGuid(), null, Guid.NewGuid(), "WT-QD", 1000, 0, DateTime.UtcNow);
        ticket.PayableWeightKg.ShouldBe(1000m); // chưa có chỉ số: Payable = Net

        ticket.ApplyQuality(2m, 18m, Rule(), confirmOverThreshold: false);
        ticket.PayableWeightKg.ShouldBe(934.419m);

        ticket.SetWeights(500, 0);

        // 500 × 2% = 10.000; (500 − 10) × (18 − 14)/(100 − 14) = 22.7907 → 22.791; 500 − 10 − 22.791 = 467.209
        ticket.NetWeightKg.ShouldBe(500m);
        ticket.ImpurityKg.ShouldBe(10.000m);
        ticket.MoistureKg.ShouldBe(22.791m);
        ticket.PayableWeightKg.ShouldBe(467.209m);
        ticket.StandardMoisturePercent.ShouldBe(14m);
    }

    [Fact]
    public void Property_Net_Minus_Deductions_Equals_Payable_For_1000_Random_Inputs()
    {
        var rnd = new Random(20261229);
        var checkedCount = 0;
        while (checkedCount < 1000)
        {
            var net = Math.Round((decimal)(rnd.NextDouble() * 50_000 + 0.001), 3);
            var impurity = Math.Round((decimal)(rnd.NextDouble() * 20), 2);
            var moisture = Math.Round((decimal)(rnd.NextDouble() * 40), 2);
            var standard = Math.Round((decimal)(rnd.NextDouble() * 20), 2);
            var exempt = Math.Round((decimal)(rnd.NextDouble() * 3), 2);

            var r = QualityDeductionCalculator.Calculate(net, impurity, moisture, Rule(standard, exempt));

            (r.NetWeightKg - r.ImpurityKg - r.MoistureKg).ShouldBe(r.PayableWeightKg);
            r.PayableWeightKg.ShouldBeGreaterThan(0m);
            r.ImpurityKg.ShouldBeGreaterThanOrEqualTo(0m);
            r.MoistureKg.ShouldBeGreaterThanOrEqualTo(0m);
            r.PayableWeightKg.ShouldBe(Math.Round(r.PayableWeightKg, 3));
            checkedCount++;
        }
    }
}
