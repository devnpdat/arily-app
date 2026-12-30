using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Arily.Enums;

namespace Arily.Collection.Receipts;

/// <summary>Chuyển các dòng phiếu thành bytes ESC/POS. Hàm thuần.</summary>
public static class EscPosEncoder
{
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;
    private const byte Lf = 0x0A;

    public static byte[] Encode(IEnumerable<ReceiptLine> lines, ReceiptCharset charset)
    {
        var bytes = new List<byte>();

        // ESC @: khởi tạo máy in.
        bytes.AddRange(new byte[] { Esc, 0x40 });

        foreach (var line in lines)
        {
            // ESC a n: căn lề (0 trái, 1 giữa). ESC E n: in đậm.
            bytes.AddRange(new byte[] { Esc, 0x61, line.Align == ReceiptAlign.Center ? (byte)1 : (byte)0 });
            bytes.AddRange(new byte[] { Esc, 0x45, line.Bold ? (byte)1 : (byte)0 });
            bytes.AddRange(EncodeText(line.Text, charset));
            bytes.Add(Lf);
        }

        // Trả về mặc định rồi feed + cắt giấy: GS V 66 n (cắt một phần sau khi feed n bước).
        bytes.AddRange(new byte[] { Esc, 0x45, 0x00, Esc, 0x61, 0x00 });
        bytes.AddRange(new byte[] { Lf, Lf, Lf });
        bytes.AddRange(new byte[] { Gs, 0x56, 0x42, 0x00 });
        return bytes.ToArray();
    }

    /// <summary>Bỏ dấu tiếng Việt: FormD rồi bỏ dấu kết hợp, đ → d, Đ → D.</summary>
    public static string RemoveDiacritics(string text)
    {
        var d = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static byte[] EncodeText(string text, ReceiptCharset charset)
    {
        if (charset == ReceiptCharset.Unicode)
            return Encoding.UTF8.GetBytes(text.Normalize(NormalizationForm.FormC));

        var plain = RemoveDiacritics(text);
        var result = new byte[plain.Length];
        for (var i = 0; i < plain.Length; i++)
            result[i] = plain[i] < 0x80 ? (byte)plain[i] : (byte)'?';
        return result;
    }
}
