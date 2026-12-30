using System;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Arily.FarmerLinks;

/// <summary>P3-07: HTML cho trang chọn kỳ, trang in A4 và trang xác minh. Không JS. Mọi giá trị qua HtmlEncoder.</summary>
public static class CreditStatementHtmlRenderer
{
    public const string ConsentText =
        "Tôi tự xuất sổ này để đưa cho tổ chức tôi chọn. Arily và thương lái không gửi sổ này cho ai.";

    public const string Disclaimer = "Đây là bản sao số liệu giao dịch, không phải đánh giá tín dụng";

    private const string Css =
        "body{font-family:sans-serif;font-size:18px;line-height:1.5;margin:0;padding:12px;color:#111;background:#fff}" +
        "h1{font-size:24px;margin:0 0 8px}table{width:100%;border-collapse:collapse}" +
        "th,td{padding:6px 4px;border:1px solid #999;text-align:right}th:first-child,td:first-child{text-align:left}" +
        ".m{color:#444}.t td{font-weight:bold}label{display:block;margin:12px 0}" +
        "@media print{@page{size:A4;margin:15mm}button,a.np{display:none}}";

    public static string RenderForm(string token)
    {
        var sb = new StringBuilder(2048);
        Head(sb, "Xuất bản sao sổ giao dịch");
        sb.Append("<h1>Xuất bản sao sổ giao dịch</h1>")
          .Append("<form method=\"post\" action=\"/f/").Append(Uri.EscapeDataString(token)).Append("/statement\">")
          .Append("<label>Kỳ xuất sổ <select name=\"months\">")
          .Append("<option value=\"3\">3 tháng gần nhất</option><option value=\"6\">6 tháng gần nhất</option>")
          .Append("<option value=\"12\">12 tháng gần nhất</option></select></label>")
          .Append("<label><input type=\"checkbox\" name=\"consent\" value=\"true\"> ").Append(Enc(ConsentText)).Append("</label>")
          .Append("<button type=\"submit\">Xuất sổ</button></form>")
          .Append("<p class=\"m\">").Append(Enc(Disclaimer)).Append(".</p>")
          .Append("<a class=\"np\" href=\"/f/").Append(Uri.EscapeDataString(token)).Append("\">Về sổ nợ</a></body></html>");
        return sb.ToString();
    }

    public static string RenderNotice(string message, string token)
    {
        var sb = new StringBuilder(1024);
        Head(sb, "Xuất bản sao sổ giao dịch");
        sb.Append("<p>").Append(Enc(message)).Append("</p><a class=\"np\" href=\"/f/")
          .Append(Uri.EscapeDataString(token)).Append("/statement\">Quay lại</a></body></html>");
        return sb.ToString();
    }

    public static string RenderStatement(CreditStatementModel m)
    {
        var sb = new StringBuilder(8 * 1024);
        Head(sb, "Bản sao sổ giao dịch " + m.ReferenceNo);
        sb.Append("<h1>Bản sao sổ giao dịch</h1>");
        sb.Append("<div>Thương lái: <b>").Append(Enc(m.TenantName)).Append("</b></div>");
        sb.Append("<div>Nông dân: <b>").Append(Enc(m.FarmerName)).Append("</b> · SĐT ").Append(Enc(m.MaskedPhone)).Append("</div>");
        sb.Append("<div>Kỳ: ").Append(Enc(Date(m.PeriodFrom))).Append(" đến ").Append(Enc(Date(m.PeriodTo))).Append("</div>");
        sb.Append("<div class=\"m\">Số tham chiếu: <b>").Append(Enc(m.ReferenceNo)).Append("</b> · Mã xác minh: <b>")
          .Append(Enc(m.VerificationCode)).Append("</b></div>");
        sb.Append("<div class=\"m\">Xuất ngày ").Append(Enc(m.IssuedAt.AddHours(7).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)))
          .Append(" (giờ VN), có hiệu lực đến ").Append(Enc(m.ExpiresAt.AddHours(7).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)))
          .Append(". Kiểm tra tại /verify/statement.</div>");

        sb.Append("<table><tr><th>Tháng</th><th>Số phiếu cân</th><th>Khối lượng tính tiền (kg)</th>")
          .Append("<th>Tiền hàng</th><th>Đã trả</th><th>Số dư cuối tháng</th></tr>");
        foreach (var r in m.Rows)
        {
            sb.Append("<tr><td>").Append(r.Month.ToString("00", CultureInfo.InvariantCulture)).Append('/').Append(r.Year.ToString("0000", CultureInfo.InvariantCulture))
              .Append("</td><td>").Append(r.TicketCount.ToString(CultureInfo.InvariantCulture))
              .Append("</td><td>").Append(Enc(Kg(r.PayableKg)))
              .Append("</td><td>").Append(Enc(FarmerPortalHtmlRenderer.FormatMoney(r.GoodsAmount)))
              .Append("</td><td>").Append(Enc(FarmerPortalHtmlRenderer.FormatMoney(r.PaidAmount)))
              .Append("</td><td>").Append(Enc(FarmerPortalHtmlRenderer.FormatMoney(r.EndBalance))).Append("</td></tr>");
        }
        sb.Append("<tr class=\"t\"><td>Tổng</td><td>").Append(m.TotalTicketCount.ToString(CultureInfo.InvariantCulture))
          .Append("</td><td>").Append(Enc(Kg(m.TotalPayableKg)))
          .Append("</td><td>").Append(Enc(FarmerPortalHtmlRenderer.FormatMoney(m.TotalGoodsAmount)))
          .Append("</td><td>").Append(Enc(FarmerPortalHtmlRenderer.FormatMoney(m.TotalPaidAmount)))
          .Append("</td><td>").Append(Enc(FarmerPortalHtmlRenderer.FormatMoney(m.EndingBalance))).Append("</td></tr></table>");

        sb.Append("<p>Số dư dương: thương lái còn nợ nông dân. Số dư âm: nông dân đã ứng trước.</p>");
        sb.Append("<p><b>").Append(Enc(Disclaimer)).Append(".</b></p>");
        sb.Append("<button type=\"button\" onclick=\"window.print()\">In</button></body></html>");
        return sb.ToString();
    }

    public static string RenderVerify(CreditStatementVerifyResult r)
    {
        var sb = new StringBuilder(2048);
        Head(sb, "Xác minh bản sao sổ giao dịch");
        sb.Append("<h1>Xác minh bản sao sổ giao dịch</h1>");
        var label = r.Status switch
        {
            CreditStatementVerifyStatus.Valid => "Hợp lệ",
            CreditStatementVerifyStatus.Expired => "Đã hết hạn",
            CreditStatementVerifyStatus.Revoked => "Đã bị thu hồi",
            _ => "Không hợp lệ"
        };
        sb.Append("<p><b>").Append(Enc(label)).Append("</b></p>");
        if (r.Status != CreditStatementVerifyStatus.Invalid)
        {
            sb.Append("<table>");
            Row(sb, "Thương lái", r.TenantName ?? "");
            Row(sb, "Nông dân", r.MaskedFarmerName ?? "");
            if (r.PeriodFrom.HasValue && r.PeriodTo.HasValue)
                Row(sb, "Kỳ", Date(r.PeriodFrom.Value) + " đến " + Date(r.PeriodTo.Value));
            if (r.TotalGoodsAmount.HasValue)
                Row(sb, "Tổng tiền hàng", FarmerPortalHtmlRenderer.FormatMoney(r.TotalGoodsAmount.Value));
            if (r.EndingBalance.HasValue)
                Row(sb, "Số dư cuối kỳ", FarmerPortalHtmlRenderer.FormatMoney(r.EndingBalance.Value));
            sb.Append("</table>");
        }
        sb.Append("<p class=\"m\">").Append(Enc(Disclaimer)).Append(".</p></body></html>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string label, string value)
        => sb.Append("<tr><td>").Append(Enc(label)).Append("</td><td>").Append(Enc(value)).Append("</td></tr>");

    private static string Date(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Kg(decimal kg) => kg.ToString("#,##0.###", CultureInfo.InvariantCulture).Replace(',', '.');

    private static void Head(StringBuilder sb, string title)
    {
        sb.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\">")
          .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
          .Append("<meta name=\"robots\" content=\"noindex\"><title>").Append(Enc(title)).Append("</title>")
          .Append("<style>").Append(Css).Append("</style></head><body>");
    }

    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(new TextEncoderSettings(
        UnicodeRanges.BasicLatin, UnicodeRanges.Latin1Supplement, UnicodeRanges.LatinExtendedA,
        UnicodeRanges.LatinExtendedB, UnicodeRanges.LatinExtendedAdditional));

    private static string Enc(string s) => Encoder.Encode(s);
}
