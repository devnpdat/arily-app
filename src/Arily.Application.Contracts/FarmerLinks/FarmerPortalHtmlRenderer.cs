using System;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Arily.Enums;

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

        if (m.PriceCommitments.Count > 0)
        {
            sb.Append("<h2>Giá hẹn</h2>");
            foreach (var c in m.PriceCommitments)
            {
                sb.Append("<p>Thương lái hẹn mua ").Append(Enc(c.ProductName))
                  .Append(" giá ").Append(Enc(FormatMoney(c.PricePerKg)))
                  .Append("/kg, thu hoạch từ ").Append(Enc(FormatDate(c.HarvestFrom.ToDateTime(TimeOnly.MinValue))))
                  .Append(" đến ").Append(Enc(FormatDate(c.HarvestTo.ToDateTime(TimeOnly.MinValue)))).Append(".</p>");
                if (c.Confirmed)
                {
                    sb.Append("<div class=\"m\">Bác đã xác nhận");
                    if (c.ConfirmedAt.HasValue)
                        sb.Append(" ngày ").Append(Enc(FormatDate(c.ConfirmedAt.Value)));
                    sb.Append(".</div>");
                }
                else
                {
                    var action = Base(token) + "/price-commitments/" + c.Id.ToString();
                    sb.Append("<form method=\"post\" action=\"").Append(action)
                      .Append("/confirm\"><button type=\"submit\">Đồng ý giá này</button></form>")
                      .Append("<form method=\"post\" action=\"").Append(action)
                      .Append("/reject\"><input type=\"text\" name=\"reason\" maxlength=\"200\" placeholder=\"Lý do (không bắt buộc)\">")
                      .Append("<button type=\"submit\">Không đồng ý</button></form>");
                }
            }
        }

        AppendHarvestForecasts(sb, m, token);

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
                if (r.TicketId != null)
                    sb.Append("<br><a href=\"").Append(Base(token)).Append("/tickets/").Append(r.TicketId.Value.ToString())
                      .Append("\">Xem phiếu cân</a>");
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

    private static void AppendHarvestForecasts(StringBuilder sb, FarmerPortalViewModel m, string token)
    {
        sb.Append("<h2>Lịch thu hoạch</h2>");
        foreach (var f in m.HarvestForecasts)
        {
            sb.Append("<p>").Append(Enc(f.ProductName))
              .Append(": từ ").Append(Enc(FormatDate(f.ExpectedFrom.ToDateTime(TimeOnly.MinValue))))
              .Append(" đến ").Append(Enc(FormatDate(f.ExpectedTo.ToDateTime(TimeOnly.MinValue))));
            if (f.EstimatedKg.HasValue)
                sb.Append(", khoảng ").Append(Enc(Kg(f.EstimatedKg.Value)));
            sb.Append(".</p><form method=\"post\" action=\"").Append(Base(token)).Append("/harvest-forecasts/")
              .Append(f.Id.ToString()).Append("/cancel\"><button type=\"submit\">Huỷ lịch này</button></form>");
        }

        if (m.ProductFilterVisible)
        {
            sb.Append("<form method=\"get\" action=\"").Append(Base(token)).Append("\">")
              .Append("<label>Tìm nông sản<input type=\"search\" name=\"q\" maxlength=\"100\" value=\"")
              .Append(Enc(m.ProductQuery ?? string.Empty)).Append("\"></label>")
              .Append("<button type=\"submit\">Tìm</button></form>");
        }

        if (m.ProductOptions.Count == 0)
        {
            if (m.ProductFilterVisible && !string.IsNullOrEmpty(m.ProductQuery))
                sb.Append("<p>Không tìm thấy nông sản phù hợp.</p>");
            return;
        }

        sb.Append("<p>Báo vườn sắp thu hoạch:</p>")
          .Append("<form method=\"post\" action=\"").Append(Base(token)).Append("/harvest-forecasts\">")
          .Append("<label>Nông sản<select name=\"productId\" required>");
        foreach (var p in m.ProductOptions)
            sb.Append("<option value=\"").Append(p.Id.ToString()).Append("\">").Append(Enc(p.Name)).Append("</option>");
        sb.Append("</select></label>")
          .Append("<label>Thu hoạch từ ngày<input type=\"date\" name=\"expectedFrom\" required></label>")
          .Append("<label>Đến ngày<input type=\"date\" name=\"expectedTo\" required></label>")
          .Append("<label>Sản lượng ước tính (kg, không bắt buộc)<input type=\"number\" name=\"estimatedKg\" min=\"1\" max=\"1000000\" step=\"any\"></label>")
          .Append("<label>Ghi chú (không bắt buộc)<input type=\"text\" name=\"note\" maxlength=\"200\"></label>")
          .Append("<button type=\"submit\">Báo thu hoạch</button></form>");
    }

    public static string DiaryEventLabel(FarmingDiaryEventType t) => t switch
    {
        FarmingDiaryEventType.BonPhan => "Bón phân",
        FarmingDiaryEventType.PhunThuoc => "Phun thuốc",
        FarmingDiaryEventType.TuoiNuoc => "Tưới nước",
        FarmingDiaryEventType.CatTia => "Cắt tỉa",
        FarmingDiaryEventType.ThuHoach => "Thu hoạch",
        FarmingDiaryEventType.SauBenh => "Sâu bệnh",
        _ => "Việc khác"
    };

    /// <summary>P3-05: nhật ký canh tác. Ảnh hiện trực tiếp, ghi âm chỉ có nút nghe (thẻ audio có sẵn nút, không cần JS).</summary>
    public static string RenderDiary(FarmerDiaryResult d, string token, DateOnly today)
    {
        var sb = new StringBuilder(8 * 1024);
        Head(sb, "Nhật ký canh tác");
        sb.Append("<h1>Nhật ký canh tác</h1>");
        sb.Append("<a href=\"").Append(Base(token)).Append("\">Về sổ công nợ</a>");

        sb.Append("<form method=\"post\" enctype=\"multipart/form-data\" action=\"").Append(Base(token)).Append("/diary\">")
          .Append("<label>Việc đã làm<select name=\"eventType\" required>");
        foreach (var t in Enum.GetValues<FarmingDiaryEventType>())
            sb.Append("<option value=\"").Append(((int)t).ToString(CultureInfo.InvariantCulture)).Append("\">")
              .Append(Enc(DiaryEventLabel(t))).Append("</option>");
        sb.Append("</select></label>")
          .Append("<label>Ngày làm<input type=\"date\" name=\"performedOn\" required value=\"")
          .Append(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append("\" max=\"")
          .Append(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append("\"></label>");
        if (d.GardenOptions.Count > 0)
        {
            sb.Append("<label>Vườn<select name=\"gardenId\"><option value=\"\">Không chọn</option>");
            foreach (var g in d.GardenOptions)
                sb.Append("<option value=\"").Append(g.Id.ToString()).Append("\">").Append(Enc(g.Name)).Append("</option>");
            sb.Append("</select></label>");
        }
        sb.Append("<label>Tên thuốc / phân (không bắt buộc)<input type=\"text\" name=\"inputName\" maxlength=\"200\"></label>")
          .Append("<label>Liều lượng (không bắt buộc)<input type=\"text\" name=\"dosage\" maxlength=\"200\"></label>")
          .Append("<label>Ghi chú (không bắt buộc)<textarea name=\"note\" maxlength=\"1000\" rows=\"3\"></textarea></label>")
          .Append("<label>Ảnh (tối đa 3 ảnh, mỗi ảnh 5 MB)<input type=\"file\" name=\"photos\" accept=\"image/jpeg,image/png,image/webp\" multiple></label>")
          .Append("<label>Ghi âm (1 file, tối đa 3 MB)<input type=\"file\" name=\"voice\" accept=\"audio/*\"></label>")
          .Append("<button type=\"submit\">Lưu nhật ký</button></form>");

        if (d.Entries.Count == 0)
            sb.Append("<p>Chưa có nhật ký nào.</p>");
        foreach (var e in d.Entries)
        {
            sb.Append("<p><b>").Append(Enc(FormatDate(e.PerformedOn.ToDateTime(TimeOnly.MinValue)))).Append(" - ")
              .Append(Enc(DiaryEventLabel(e.EventType))).Append("</b>");
            if (!string.IsNullOrWhiteSpace(e.GardenName))
                sb.Append("<br>Vườn: ").Append(Enc(e.GardenName));
            if (!string.IsNullOrWhiteSpace(e.InputName))
                sb.Append("<br>Thuốc/phân: ").Append(Enc(e.InputName));
            if (!string.IsNullOrWhiteSpace(e.Dosage))
                sb.Append("<br>Liều lượng: ").Append(Enc(e.Dosage));
            if (!string.IsNullOrWhiteSpace(e.Note))
                sb.Append("<br>").Append(Enc(e.Note));
            sb.Append("</p>");
            foreach (var a in e.Attachments)
            {
                var url = Base(token) + "/diary/files/" + a.Id.ToString();
                if (a.Kind == FarmingDiaryAttachmentKind.Photo)
                    sb.Append("<img src=\"").Append(url).Append("\" alt=\"Ảnh\" style=\"max-width:100%\">");
                else
                    sb.Append("<audio controls preload=\"none\" src=\"").Append(url).Append("\"></audio>");
            }
        }

        if (d.NextCursor != null)
            sb.Append("<a href=\"").Append(Base(token)).Append("/diary?cursor=")
              .Append(UrlEncoder.Default.Encode(d.NextCursor)).Append("\">Xem thêm</a>");

        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string Base(string token) => "/f/" + UrlEncoder.Default.Encode(token);

    private static string Kg(decimal v) => WeightUnitConverter.Format(v, WeightUnit.Kg);

    private static string Weight(decimal kg, WeightUnit? unit) => WeightUnitConverter.Format(kg, unit ?? WeightUnit.Kg);

    private const string ExtraCss =
        "<style>button{display:block;width:100%;font-size:22px;padding:14px;margin:12px 0}" +
        "select,textarea{width:100%;font-size:20px;margin:6px 0;box-sizing:border-box}</style>";

    public static string RenderTicket(FarmerTicketModel t, string token)
    {
        var sb = new StringBuilder(8 * 1024);
        Head(sb, "Phiếu cân");
        sb.Append(ExtraCss);
        sb.Append("<h1>Phiếu cân ").Append(Enc(t.TicketNo)).Append("</h1>");
        sb.Append("<div class=\"m\">Ngày ").Append(Enc(FormatDate(t.Date))).Append(" · ").Append(Enc(t.ProductName)).Append("</div>");
        sb.Append("<table>");
        Row(sb, "Cân tổng", Weight(t.GrossWeightKg, t.InputUnit));
        Row(sb, "Trừ bì", Weight(t.TareWeightKg, t.InputUnit));
        Row(sb, "Cân tịnh", Weight(t.NetWeightKg, t.InputUnit));
        Row(sb, "Khối lượng tính tiền", Weight(t.PayableWeightKg, t.InputUnit));
        Row(sb, "Đơn giá", FormatMoney(t.UnitPriceVnd) + "/kg");
        sb.Append("</table>");
        sb.Append("<div class=\"b\">Thành tiền: ").Append(Enc(FormatMoney(t.TotalAmountVnd))).Append("</div>");

        if (t.Deductions.Count > 0)
        {
            sb.Append("<h2>Các khoản trừ</h2>");
            foreach (var d in t.Deductions)
                sb.Append("<p><b>").Append(Enc(d.Label)).Append("</b><br>").Append(Enc(d.Explanation)).Append("</p>");
        }

        var b = Base(token);
        if (t.ActiveDisputeNo != null)
        {
            sb.Append("<p>Bác đã gửi khiếu nại cho phiếu này.</p><a href=\"").Append(b).Append("/disputes/")
              .Append(UrlEncoder.Default.Encode(t.ActiveDisputeNo)).Append("\">Xem khiếu nại ").Append(Enc(t.ActiveDisputeNo)).Append("</a>");
        }
        else
        {
            if (t.Acknowledged)
            {
                sb.Append("<p>Bác đã xem phiếu này.</p>");
            }
            else
            {
                sb.Append("<form method=\"post\" action=\"").Append(b).Append("/tickets/").Append(t.TicketId.ToString())
                  .Append("/ack\"><button type=\"submit\">Tôi đã xem phiếu</button></form>");
            }

            sb.Append("<h2>Tôi thấy sai</h2><form method=\"post\" action=\"").Append(b).Append("/disputes\">")
              .Append("<input type=\"hidden\" name=\"TicketId\" value=\"").Append(t.TicketId.ToString()).Append("\">")
              .Append("<input type=\"hidden\" name=\"ClientRequestId\" value=\"").Append(t.NewClientRequestId.ToString()).Append("\">")
              .Append("<label>Sai ở đâu?<select name=\"QuickReason\">")
              .Append("<option value=\"1\">Cân sai</option><option value=\"2\">Giá sai</option>")
              .Append("<option value=\"3\">Trừ sai</option><option value=\"4\">Thiếu tiền</option>")
              .Append("<option value=\"9\">Khác</option></select></label>")
              .Append("<label>Ghi chú (không bắt buộc)<textarea name=\"Note\" rows=\"4\" maxlength=\"500\"></textarea></label>")
              .Append("<button type=\"submit\">Gửi khiếu nại</button></form>");
        }

        sb.Append("<a href=\"").Append(b).Append("\">Về sổ nợ</a></body></html>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string label, string value)
        => sb.Append("<tr><td>").Append(Enc(label)).Append("</td><td class=\"r\">").Append(Enc(value)).Append("</td></tr>");

    public static string RenderAckThanks(string token)
        => RenderNotice("Cảm ơn bác đã xem phiếu", token);

    public static string RenderNotice(string message, string token)
    {
        var sb = new StringBuilder(1024);
        Head(sb, "Sổ công nợ");
        sb.Append("<p>").Append(Enc(message)).Append("</p><a href=\"").Append(Base(token)).Append("\">Về sổ nợ</a></body></html>");
        return sb.ToString();
    }

    public static string RenderDispute(FarmerDisputeModel d, string token, bool reopenNotAllowed = false)
    {
        var sb = new StringBuilder(8 * 1024);
        Head(sb, "Khiếu nại");
        sb.Append(ExtraCss);
        sb.Append("<h1>Khiếu nại ").Append(Enc(d.DisputeNo)).Append("</h1>");
        sb.Append("<div class=\"b\">").Append(Enc(d.StatusLabel)).Append("</div>");
        sb.Append("<div class=\"m\">Gửi ngày ").Append(Enc(FormatDate(d.OpenedAt))).Append("</div>");
        if (!d.IsResolved && d.Status != DisputeStatus.Withdrawn)
            sb.Append("<div class=\"m\">Thương lái sẽ trả lời trước ngày ").Append(Enc(FormatDate(d.DueAt))).Append("</div>");

        if (d.IsResolved)
        {
            sb.Append("<h2>Kết quả</h2><p>").Append(Enc(d.OutcomeLabel ?? string.Empty)).Append("</p>");
            if (!string.IsNullOrWhiteSpace(d.Explanation))
                sb.Append("<p>").Append(Enc(d.Explanation!)).Append("</p>");
        }

        if (reopenNotAllowed)
            sb.Append("<p>Thương lái sẽ liên hệ lại với bác.</p>");

        if (d.CanGiveFeedback)
        {
            var action = Base(token) + "/disputes/" + UrlEncoder.Default.Encode(d.DisputeNo) + "/feedback";
            sb.Append("<form method=\"post\" action=\"").Append(action)
              .Append("\"><input type=\"hidden\" name=\"Agree\" value=\"true\"><button type=\"submit\">Đã rõ</button></form>")
              .Append("<form method=\"post\" action=\"").Append(action)
              .Append("\"><input type=\"hidden\" name=\"Agree\" value=\"false\"><button type=\"submit\">Chưa đồng ý</button></form>");
        }
        else if (d.Feedback != null)
        {
            sb.Append("<p>Bác đã gửi phản hồi.</p>");
        }

        if (d.Events.Count > 0)
        {
            sb.Append("<h2>Diễn biến</h2><table>");
            foreach (var e in d.Events)
                sb.Append("<tr><td>").Append(Enc(FormatDate(e.At))).Append("</td><td>").Append(Enc(e.Label)).Append("</td></tr>");
            sb.Append("</table>");
        }

        sb.Append("<a href=\"").Append(Base(token)).Append("/tickets/").Append(d.SubjectId.ToString())
          .Append("\">Xem phiếu cân</a><a href=\"").Append(Base(token)).Append("\">Về sổ nợ</a></body></html>");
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
