using System.Text;
using System.Text.RegularExpressions;

namespace Arily.Privacy;

/// <summary>Chuẩn hoá SĐT trước khi tạo blind index, và nhận diện chuỗi lọc "trông như SĐT".</summary>
public static class PiiPhone
{
    // Số nội địa VN: 0 + 8..10 chữ số (di động 10 số, bàn 10-11 số).
    private static readonly Regex PhoneLike = new(@"^0\d{8,10}\z", RegexOptions.Compiled);

    /// <summary>Bỏ khoảng trắng và ký tự phân cách (. - ( )), đổi +84xxx / 84xxx (11-12 chữ số) thành 0xxx.</summary>
    public static string Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return string.Empty;

        var sb = new StringBuilder(phone.Length);
        foreach (var ch in phone)
        {
            if (char.IsWhiteSpace(ch) || ch is '.' or '-' or '(' or ')')
                continue;
            sb.Append(ch);
        }

        var s = sb.ToString();
        if (s.StartsWith("+84", System.StringComparison.Ordinal))
            return "0" + s.Substring(3);

        if (s.StartsWith("84", System.StringComparison.Ordinal) && s.Length is 11 or 12 && IsAllDigits(s))
            return "0" + s.Substring(2);

        return s;
    }

    public static bool LooksLikePhone(string? input) => PhoneLike.IsMatch(Normalize(input));

    /// <summary>
    /// Blind index của SĐT (sau khi chuẩn hoá). Trả null nếu SĐT rỗng hoặc chưa có protector
    /// (chỉ xảy ra ngoài host ABP, ví dụ unit test thuần).
    /// </summary>
    public static string? ComputeHash(string? phone)
    {
        var protector = PiiProtectorAccessor.Current;
        if (protector == null)
            return null;

        var normalized = Normalize(phone);
        return normalized.Length == 0 ? null : protector.BlindIndex(normalized);
    }

    private static bool IsAllDigits(string s)
    {
        foreach (var ch in s)
        {
            if (!char.IsAsciiDigit(ch))
                return false;
        }
        return true;
    }
}
