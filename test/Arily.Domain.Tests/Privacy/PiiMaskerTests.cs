using Shouldly;
using Xunit;

namespace Arily.Privacy;

public class PiiMaskerTests
{
    [Theory]
    [InlineData("0901234123", "090****123")]
    [InlineData("+84901234123", "+8490****123")]
    [InlineData("84901234123", "8490****123")]
    [InlineData("0123456", "012*456")]
    [InlineData("12345", "*****")]
    [InlineData("123456", "******")]
    public void MaskPhone_masks_middle_digits(string input, string expected)
    {
        PiiMasker.MaskPhone(input).ShouldBe(expected);
    }

    [Fact]
    public void MaskPhone_null_returns_null()
    {
        PiiMasker.MaskPhone(null).ShouldBeNull();
    }

    [Fact]
    public void MaskPhone_empty_returns_empty()
    {
        PiiMasker.MaskPhone("").ShouldBe("");
    }
}
