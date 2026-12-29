using System;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Arily.FarmerLinks;

/// <summary>HTML server-render nhẹ cho nông dân: không JS, CSS inline nhỏ, chữ to. Mọi giá trị đều qua HtmlEncoder.</summary>
public static class FarmerPortalHtmlRenderer
{
    private const string Css =
        "body{font-family:sans-serif;font-size:20px;line-height:1.5;margin:0;padding:12px;color:#111;background:#fff}" +
        "h1{font-size:24px;margin:0 0 4px}.m{color:#444}.b{font-size:32px;font-weight:bold;margin:12px 0}" +
        "table{width:100%;border-collapse:collapse}td{padding:8px 4px;border-bottom:1px solid #ccc;vertical-align:top}" +
        ".r{text-align:right}a{display:block;margin:16px 0;font-size:22px}";

    public static string RenderMessage(string message)
    {
        var sb = new StringBuilder(1024);
        Head(sb, "Sổ công nợ");
        sb.Append("<p>").Append(Enc(message)).Append("</p></body></html>");
        return sb.ToString();
    }

    public static string RenderLedger(FarmerPortalViewModel m, string token)
    {
        var sb = new StringBuilder(8 * 1024);
        Head(sb, "Sổ công nợ");
        sb.Append("<h1>").Append(Enc(m.DisplayName)).Append("</h1>");
        sb.Append("<div class=\"m\">SĐT: ").Append(Enc(m.MaskedPhone)).Append("</div>");
        sb.Append("<div class=\"m\">Số dư tính đến ").Append(Enc(FormatDate(m.AsOf))).Append("</div>");
        sb.Append("<div class=\"b\">").Append(Enc(BalanceText(m.BalanceDirection, m.BalanceVnd, long_: true))).Append("</div>");

        if (m.Rows.Count == 0)
        {
            sb.Append("<p>Chưa có giao dịch nào.</p>");
        }
        else
        {
            sb.Append("<table>");
            foreach (var r in m.Rows)
            {
                sb.Append("<tr><td>").Append(Enc(FormatDate(r.Date))).Append("<br>").Append(Enc(r.KindLabel));
                if (!string.IsNullOrWhiteSpace(r.Ref))
                    sb.Append(" <span class=\"m\">").Append(Enc(r.Ref)).Append("</span>");
                sb.Append("</td><td class=\"r\">").Append(Enc(FormatSigned(r.AmountVnd)))
                  .Append("<br><span class=\"m\">Dư: ")
                  .Append(Enc(BalanceText(FarmerPortalViewModel.DirectionOf(r.BalanceAfterVnd), r.BalanceAfterVnd, long_: false)))
                  .Append("</span></td></tr>");
            }
            sb.Append("</table>");
        }

        if (m.NextCursor != null)
        {
            sb.Append("<a href=\"/f/").Append(UrlEncoder.Default.Encode(token))
              .Append("/more?cursor=").Append(UrlEncoder.Default.Encode(m.NextCursor)).Append("\">Xem thêm</a>");
        }

        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>Diễn đạt ai nợ ai; số luôn là giá trị tuyệt đối.</summary>
    public static string BalanceText(FarmerBalanceDirection direction, decimal balanceVnd, bool long_)
    {
        var abs = FormatMoney(Math.Abs(balanceVnd));
        return direction switch
        {
            FarmerBalanceDirection.TraderOwesFarmer => (long_ ? "Thương lái còn nợ bác " : "Nợ bác ") + abs,
            FarmerBalanceDirection.FarmerOwesTrader => (long_ ? "Bác đã ứng trước, còn nợ thương lái " : "Bác nợ ") + abs,
            _ => "Đã thanh toán đủ"
        };
    }

    /// <summary>Số tiền giao dịch có dấu: "+" (nợ tăng) hoặc "−" U+2212 (nợ giảm).</summary>
    public static string FormatSigned(decimal vnd)
    {
        var rounded = VndMoney.Round(vnd);
        return (rounded < 0 ? "−" : "+") + FormatMoney(Math.Abs(rounded));
    }

    public static string FormatMoney(decimal vnd)
    {
        var rounded = VndMoney.Round(vnd);
        var s = Math.Abs(rounded).ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');
        return (rounded < 0 ? "-" : string.Empty) + s + "đ";
    }

    public static string FormatDate(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static void Head(StringBuilder sb, string title)
    {
        sb.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\">")
          .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
          .Append("<meta name=\"robots\" content=\"noindex\"><title>").Append(Enc(title)).Append("</title>")
          .Append("<style>").Append(Css).Append("</style></head><body>");
    }

    // Cho phép chữ Latin có dấu (tiếng Việt) đi thẳng ra UTF-8; vẫn escape < > & " '.
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(new TextEncoderSettings(
        UnicodeRanges.BasicLatin, UnicodeRanges.Latin1Supplement, UnicodeRanges.LatinExtendedA,
        UnicodeRanges.LatinExtendedB, UnicodeRanges.LatinExtendedAdditional));

    private static string Enc(string s) => Encoder.Encode(s);
}
