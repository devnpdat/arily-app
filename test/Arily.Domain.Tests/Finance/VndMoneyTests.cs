using Shouldly;
using Xunit;

namespace Arily.Finance;

public class VndMoneyTests
{
    [Theory]
    [InlineData(1234.5, 1235)]
    [InlineData(1234.4, 1234)]
    [InlineData(-0.5, -1)]
    public void Round_Should_Round_Half_Away_From_Zero(double input, double expected)
    {
        VndMoney.Round((decimal)input).ShouldBe((decimal)expected);
    }
}
