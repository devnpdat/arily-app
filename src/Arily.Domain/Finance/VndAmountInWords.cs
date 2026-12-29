using System;
using System.Collections.Generic;

namespace Arily.Finance;

/// <summary>Đọc số tiền VND bằng chữ tiếng Việt (vd 1.005.000 → "Một triệu không trăm linh năm nghìn đồng").</summary>
public static class VndAmountInWords
{
    private static readonly string[] Digits = { "không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín" };
    private static readonly string[] Scales = { "", "nghìn", "triệu" };

    public static string Read(decimal amount)
    {
        var rounded = VndMoney.Round(amount);
        if (rounded < 0)
            return "Âm " + Lower(Read(-rounded));

        var words = ReadInteger((long)rounded);
        return char.ToUpperInvariant(words[0]) + words[1..] + " đồng";
    }

    private static string Lower(string s) => char.ToLowerInvariant(s[0]) + s[1..];

    private static string ReadInteger(long n)
    {
        if (n == 0)
            return "không";

        const long billion = 1_000_000_000L;
        if (n >= billion)
        {
            var high = ReadInteger(n / billion) + " tỷ";
            var rest = n % billion;
            if (rest == 0) return high;
            // Phần dưới 1 tỷ đứng sau "tỷ": các nhóm đều đọc đủ (nhóm cao nhất của phần dư cũng đọc "không trăm" nếu cần).
            return high + " " + ReadBelowBillion(rest, hasHigherPart: true);
        }

        return ReadBelowBillion(n, hasHigherPart: false);
    }

    private static string ReadBelowBillion(long n, bool hasHigherPart)
    {
        var groups = new[] { (int)(n % 1000), (int)(n / 1000 % 1000), (int)(n / 1_000_000 % 1000) };
        var parts = new List<string>();
        var highest = 2;
        while (highest > 0 && groups[highest] == 0) highest--;

        for (var i = highest; i >= 0; i--)
        {
            if (groups[i] == 0) continue;
            var full = hasHigherPart || i != highest;
            var text = ReadGroup(groups[i], full);
            parts.Add(Scales[i].Length == 0 ? text : text + " " + Scales[i]);
        }
        return string.Join(" ", parts);
    }

    private static string ReadGroup(int g, bool full)
    {
        var h = g / 100;
        var t = g / 10 % 10;
        var u = g % 10;
        var words = new List<string>();

        if (h > 0 || full)
            words.Add(Digits[h] + " trăm");

        if (t > 1)
        {
            words.Add(Digits[t] + " mươi");
            if (u == 1) words.Add("mốt");
            else if (u == 5) words.Add("lăm");
            else if (u > 0) words.Add(Digits[u]);
        }
        else if (t == 1)
        {
            words.Add("mười");
            if (u == 5) words.Add("lăm");
            else if (u > 0) words.Add(Digits[u]);
        }
        else if (u > 0)
        {
            if (h > 0 || full) words.Add("linh");
            words.Add(Digits[u]);
        }

        return string.Join(" ", words);
    }
}
