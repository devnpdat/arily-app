using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace Arily.Documents;

public class DocumentNumberRandomSuffixTests
{
    [Fact]
    public void RandomSuffix_Should_Be_4_Hex_Chars_And_Spread_Beyond_32_Values()
    {
        var values = new HashSet<string>();
        for (var i = 0; i < 2000; i++)
        {
            var s = DocumentNumberGenerator.RandomSuffix();
            s.Length.ShouldBe(4);
            s.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F').ShouldBeTrue();
            values.Add(s);
        }

        // Lỗi cũ (36^4 là XOR = 32) chỉ cho tối đa 32 giá trị.
        values.Count.ShouldBeGreaterThan(32);
    }
}
