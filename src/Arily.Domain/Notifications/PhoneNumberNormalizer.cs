using System.Text.RegularExpressions;

namespace Arily.Notifications;

/// <summary>Chuẩn hoá SĐT di động Việt Nam về E.164 (+84xxxxxxxxx).</summary>
public static class PhoneNumberNormalizer
{
    // Sau mã quốc gia/số 0: 9 chữ số, đầu số di động 3,5,7,8,9.
    private static readonly Regex Pattern = new(@"^(?:\+?84|0)([35789]\d{8})$", RegexOptions.Compiled);

    public static bool TryNormalize(string? input, out string e164)
    {
        e164 = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        var cleaned = Regex.Replace(input, @"[\s\.\-\(\)]", "");
        var m = Pattern.Match(cleaned);
        if (!m.Success)
            return false;

        e164 = "+84" + m.Groups[1].Value;
        return true;
    }

    /// <summary>E.164 bỏ dấu + (định dạng Zalo yêu cầu: 84xxxxxxxxx).</summary>
    public static string ToDigitsOnly(string e164) => e164.TrimStart('+');
}
