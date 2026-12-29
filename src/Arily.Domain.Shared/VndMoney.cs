using System;

namespace Arily;

/// <summary>Quy tắc làm tròn tiền VND (không có phần lẻ).</summary>
public static class VndMoney
{
    /// <summary>Làm tròn về số nguyên đồng, .5 làm tròn ra xa số 0 (1234.5 → 1235, -0.5 → -1).</summary>
    public static decimal Round(decimal amount) => Math.Round(amount, 0, MidpointRounding.AwayFromZero);
}
