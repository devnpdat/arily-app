using System.Text;

namespace Arily.Privacy;

/// <summary>
/// Che dữ liệu cá nhân (P1-09 §4.8). Hàm thuần, không ghi log.
/// SĐT VN 0901234123 → 090****123 (giữ 3 số đầu + 3 số cuối).
/// Có tiền tố 84: +84901234123 → +8490****123 (giữ tiền tố, phần còn lại che tương đương số nội địa).
/// Dưới 7 chữ số: che toàn bộ.
/// </summary>
public static class PiiMasker
{
    public const char MaskChar = '*';
    private const int MinDigits = 7;
    private const int KeepLast = 3;

    public static string? MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return phone;

        var digitCount = 0;
        foreach (var ch in phone)
        {
            if (char.IsAsciiDigit(ch))
                digitCount++;
        }

        if (digitCount < MinDigits)
            return new string(MaskChar, phone.Length);

        var trimmed = phone.TrimStart();
        var plus = trimmed.StartsWith('+');
        var digitsOnly = new StringBuilder(digitCount);
        foreach (var ch in phone)
        {
            if (char.IsAsciiDigit(ch))
                digitsOnly.Append(ch);
        }

        // Số quốc tế VN: giữ "84" + 2 số kế tiếp (tương ứng "0" + 2 số của số nội địa).
        var vnInternational = digitsOnly.ToString().StartsWith("84") && (plus || digitCount >= 10);
        var keepFirst = vnInternational ? 4 : 3;

        if (digitCount <= keepFirst + KeepLast)
            return new string(MaskChar, phone.Length);

        var result = new StringBuilder(phone.Length);
        var seen = 0;
        foreach (var ch in phone)
        {
            if (!char.IsAsciiDigit(ch))
            {
                result.Append(ch);
                continue;
            }

            seen++;
            var keep = seen <= keepFirst || seen > digitCount - KeepLast;
            result.Append(keep ? ch : MaskChar);
        }

        return result.ToString();
    }
}
