using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Volo.Abp;

namespace Arily.Finance.VietQr;

/// <summary>
/// Sinh chuỗi QR theo chuẩn EMVCo/NAPAS VietQR (chuyển nhanh 24/7 tới tài khoản, QRIBFTTA). Thuần, không gọi dịch vụ ngoài.
/// Thứ tự tag: 00, 01, 38 (00 GUID, 01 [00 BIN, 01 số TK], 02 dịch vụ), 53, 54, 58, 62 (08 nội dung), 63 (CRC).
/// Chi tiết tag cần đối chiếu tài liệu NAPAS và quét thử bằng app ngân hàng thật trước khi phát hành.
/// </summary>
public static class VietQrPayloadBuilder
{
    public const string NapasGuid = "A000000727";
    public const string ServiceToAccount = "QRIBFTTA";
    public const int MaxContentLength = 25;
    public const int MaxAccountNumberLength = 19;
    public const int MaxAmountDigits = 13;

    public static string Build(string bankBin, string accountNumber, decimal amount, string content)
    {
        if (!VietQrBankCatalog.IsKnown(bankBin))
            throw new BusinessException(ArilyDomainErrorCodes.VietQrInvalidInput).WithData("Field", "BankBin");
        if (!IsValidAccountNumber(accountNumber))
            throw new BusinessException(ArilyDomainErrorCodes.VietQrInvalidInput).WithData("Field", "AccountNumber");

        var rounded = VndMoney.Round(amount);
        var amountText = rounded.ToString("0", CultureInfo.InvariantCulture);
        if (rounded <= 0 || amountText.Length > MaxAmountDigits)
            throw new BusinessException(ArilyDomainErrorCodes.VietQrInvalidInput).WithData("Field", "Amount");

        var transferContent = NormalizeContent(content);
        if (transferContent.Length == 0)
            throw new BusinessException(ArilyDomainErrorCodes.VietQrInvalidInput).WithData("Field", "Content");

        var accountInfo = Tlv("00", bankBin) + Tlv("01", accountNumber);
        var merchantInfo = Tlv("00", NapasGuid) + Tlv("01", accountInfo) + Tlv("02", ServiceToAccount);

        var sb = new StringBuilder();
        sb.Append(Tlv("00", "01"));
        sb.Append(Tlv("01", "12"));
        sb.Append(Tlv("38", merchantInfo));
        sb.Append(Tlv("53", "704"));
        sb.Append(Tlv("54", amountText));
        sb.Append(Tlv("58", "VN"));
        sb.Append(Tlv("62", Tlv("08", transferContent)));
        sb.Append("6304");
        sb.Append(Crc16Ccitt(sb.ToString()).ToString("X4", CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    public static bool IsValidAccountNumber(string? accountNumber) =>
        !string.IsNullOrEmpty(accountNumber)
        && accountNumber.Length >= 6
        && accountNumber.Length <= MaxAccountNumberLength
        && accountNumber.All(c => c is >= '0' and <= '9');

    /// <summary>CRC16-CCITT (poly 0x1021, init 0xFFFF, không đảo bit) trên byte ASCII.</summary>
    public static ushort Crc16Ccitt(string data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(data))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }

    /// <summary>Bỏ dấu tiếng Việt (đ/Đ → d/D), chỉ giữ A-Z a-z 0-9 và khoảng trắng đơn, cắt tối đa 25 ký tự.</summary>
    public static string NormalizeContent(string? content)
    {
        var plain = RemoveDiacritics(content ?? string.Empty);
        var sb = new StringBuilder();
        foreach (var c in plain)
        {
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9')
                sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != ' ')
                sb.Append(' ');
        }
        var result = sb.ToString().Trim();
        return result.Length > MaxContentLength ? result[..MaxContentLength].TrimEnd() : result;
    }

    public static string RemoveDiacritics(string text)
    {
        var normalized = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string Tlv(string id, string value)
    {
        if (value.Length > 99)
            throw new BusinessException(ArilyDomainErrorCodes.VietQrInvalidInput).WithData("Field", id);
        return id + value.Length.ToString("00", CultureInfo.InvariantCulture) + value;
    }
}
