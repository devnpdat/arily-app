using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Collection;

public class WeightUnitConverterTests
{
    [Theory]
    [InlineData("1250", WeightUnit.Kg, "1250")]
    [InlineData("3", WeightUnit.Yen, "30")]
    [InlineData("1.25", WeightUnit.Ta, "125")]
    [InlineData("2", WeightUnit.Tan, "2000")]
    [InlineData("0.0005", WeightUnit.Tan, "0.5")]
    [InlineData("0.001", WeightUnit.Kg, "0.001")]
    [InlineData("0", WeightUnit.Ta, "0")]
    [InlineData("0.00001", WeightUnit.Tan, "0.01")]
    [InlineData("0.00001", WeightUnit.Ta, "0.001")]
    public void ToKg_Should_Convert_Exactly(string value, WeightUnit unit, string expectedKg)
    {
        WeightUnitConverter.ToKg(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), unit)
            .ShouldBe(decimal.Parse(expectedKg, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("0.0000001", WeightUnit.Tan)]
    [InlineData("0.0000011", WeightUnit.Tan)]
    [InlineData("0.0001", WeightUnit.Kg)]
    [InlineData("0.00001", WeightUnit.Yen)]
    public void ToKg_Should_Throw_When_More_Than_3_Decimals(string value, WeightUnit unit)
    {
        var ex = Should.Throw<BusinessException>(() =>
            WeightUnitConverter.ToKg(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), unit));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeightTooPrecise);
    }

    [Theory]
    [InlineData("1250", WeightUnit.Kg, "1250")]
    [InlineData("1250", WeightUnit.Yen, "125")]
    [InlineData("1250", WeightUnit.Ta, "12.5")]
    [InlineData("500", WeightUnit.Tan, "0.5")]
    public void FromKg_Should_Convert_Back(string kg, WeightUnit unit, string expected)
    {
        WeightUnitConverter.FromKg(decimal.Parse(kg, System.Globalization.CultureInfo.InvariantCulture), unit)
            .ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Format_Kg_Should_Show_Only_Kg()
    {
        WeightUnitConverter.Format(1250m, WeightUnit.Kg).ShouldBe("1.250 kg");
        WeightUnitConverter.Format(0.5m, WeightUnit.Kg).ShouldBe("0,5 kg");
        WeightUnitConverter.Format(1250.500m, WeightUnit.Kg).ShouldBe("1.250,5 kg");
    }

    [Fact]
    public void Format_Ta_Should_Show_Unit_And_Kg_Without_Trailing_Zeros()
    {
        WeightUnitConverter.Format(1250m, WeightUnit.Ta).ShouldBe("12,5 tạ (1.250 kg)");
        WeightUnitConverter.Format(1200m, WeightUnit.Ta).ShouldBe("12 tạ (1.200 kg)");
    }

    [Fact]
    public void Format_Tan_And_Yen()
    {
        WeightUnitConverter.Format(500m, WeightUnit.Tan).ShouldBe("0,5 tấn (500 kg)");
        WeightUnitConverter.Format(1_234_567m, WeightUnit.Tan).ShouldBe("1.234,567 tấn (1.234.567 kg)");
        WeightUnitConverter.Format(125m, WeightUnit.Yen).ShouldBe("12,5 yến (125 kg)");
    }

    [Fact]
    public void Format_Fractional_Kg_Under_Unit()
    {
        WeightUnitConverter.Format(0.5m, WeightUnit.Tan).ShouldBe("0,0005 tấn (0,5 kg)");
    }
}
