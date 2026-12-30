using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Arily.Finance.PurchaseStatements;
using Volo.Abp.Content;

namespace Arily.Finance;

/// <summary>P2-02: dựng CSV và HTML (A4, bố cục mẫu 01/TNDN) cho bảng kê. Hàm thuần, không đụng DB.</summary>
public static class PurchaseStatementExporter
{
    public const string DraftNote = "Bản nháp theo mẫu 01/TNDN, cần kế toán kiểm tra";

    // Tiếng Việt cần Latin Extended-B (ơ, ư) và Extended Additional (ạ, ề ...); mọi ký tự ngoài dải đều bị mã hoá.
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(
        UnicodeRanges.BasicLatin, UnicodeRanges.Latin1Supplement, UnicodeRanges.LatinExtendedA,
        UnicodeRanges.LatinExtendedB, UnicodeRanges.LatinExtendedAdditional);

    private static readonly NumberFormatInfo ViNumber = new()
    {
        NumberGroupSeparator = ".",
        NumberDecimalSeparator = ","
    };

    public static IRemoteStreamContent ToCsv(PurchaseStatementDto s)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(CsvSafe.Cell(DraftNote)).Append("\r\n");
        sb.Append(CsvSafe.Cell("Số bảng kê")).Append(',').Append(CsvSafe.Cell(s.No)).Append("\r\n");
        sb.Append(CsvSafe.Cell("Kỳ")).Append(',')
            .Append(CsvSafe.Cell($"{s.PeriodFrom:yyyy-MM-dd} đến {s.PeriodTo:yyyy-MM-dd}")).Append("\r\n");
        if (!string.IsNullOrWhiteSpace(s.PlaceOfPurchase))
            sb.Append(CsvSafe.Cell("Địa điểm thu mua")).Append(',').Append(CsvSafe.Cell(s.PlaceOfPurchase)).Append("\r\n");

        sb.Append("STT,Ngày mua,Họ tên người bán,Địa chỉ,Số CMND/CCCD,Tên hàng hoá,Số lượng (kg),Đơn giá (VND/kg),Thành tiền (VND)\r\n");
        foreach (var l in s.Lines)
        {
            sb.Append(l.LineNo.ToString(inv)).Append(',')
                .Append(l.PurchaseDate.ToString("yyyy-MM-dd", inv)).Append(',')
                .Append(CsvSafe.Cell(l.SellerName)).Append(',')
                .Append(CsvSafe.Cell(l.SellerAddress)).Append(',')
                .Append(',') // CCCD: để trống cho người lập ghi tay
                .Append(CsvSafe.Cell(l.ItemName)).Append(',')
                .Append(l.QuantityKg.ToString("0.###", inv)).Append(',')
                .Append(l.UnitPrice.ToString("0.##", inv)).Append(',')
                .Append(l.Amount.ToString("0", inv)).Append("\r\n");
        }

        sb.Append(",,,,,Tổng cộng,,,").Append(s.TotalAmount.ToString("0", inv)).Append("\r\n");
        return CsvSafe.ToFile(sb, $"bang-ke-thu-mua-{FileSafe(s.No)}.csv");
    }

    public static IRemoteStreamContent ToHtml(PurchaseStatementDto s, PurchaseStatementBuyerInfo? buyer)
    {
        var html = BuildHtml(s, buyer);
        var bytes = new UTF8Encoding(false).GetBytes(html);
        return new RemoteStreamContent(new System.IO.MemoryStream(bytes), $"bang-ke-thu-mua-{FileSafe(s.No)}.html", "text/html");
    }

    public static string BuildHtml(PurchaseStatementDto s, PurchaseStatementBuyerInfo? buyer)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\">")
          .Append("<title>Bảng kê thu mua ").Append(E(s.No)).Append("</title>")
          .Append("<style>@page{size:A4;margin:15mm}body{font-family:'Times New Roman',serif;font-size:13px}")
          .Append("h1{text-align:center;font-size:16px;margin:8px 0}.c{text-align:center}.r{text-align:right}")
          .Append("table{width:100%;border-collapse:collapse}th,td{border:1px solid #000;padding:3px 5px}")
          .Append(".note{border:1px dashed #000;padding:4px;margin:6px 0;font-style:italic}")
          .Append(".sign{display:flex;justify-content:space-between;margin-top:30px;text-align:center}.sign div{width:45%}")
          .Append("</style></head><body>");

        sb.Append("<p class=\"c\"><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br>Độc lập - Tự do - Hạnh phúc</p>");
        sb.Append("<p class=\"r\">Mẫu số 01/TNDN</p>");
        sb.Append("<h1>BẢNG KÊ THU MUA HÀNG HOÁ, DỊCH VỤ MUA VÀO KHÔNG CÓ HOÁ ĐƠN</h1>");
        sb.Append("<p class=\"c\">Số: ").Append(E(s.No)).Append(" - Kỳ từ ")
          .Append(s.PeriodFrom.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append(" đến ")
          .Append(s.PeriodTo.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append("</p>");
        sb.Append("<div class=\"note\">").Append(E(DraftNote)).Append("</div>");

        sb.Append("<p>Tên đơn vị mua hàng: ").Append(Blank(buyer?.Name)).Append("<br>");
        sb.Append("Địa chỉ: ").Append(Blank(buyer?.Address)).Append("<br>");
        sb.Append("Mã số thuế: ").Append(Blank(buyer?.TaxCode)).Append("<br>");
        sb.Append("Địa điểm thu mua: ").Append(Blank(s.PlaceOfPurchase)).Append("</p>");

        sb.Append("<table><thead><tr><th>STT</th><th>Ngày mua</th><th>Họ tên người bán</th><th>Địa chỉ</th>")
          .Append("<th>Số CMND/CCCD</th><th>Tên hàng hoá</th><th>Số lượng (kg)</th><th>Đơn giá</th><th>Thành tiền</th></tr></thead><tbody>");
        foreach (var l in s.Lines)
        {
            sb.Append("<tr><td class=\"c\">").Append(l.LineNo.ToString(CultureInfo.InvariantCulture)).Append("</td>")
              .Append("<td>").Append(l.PurchaseDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).Append("</td>")
              .Append("<td>").Append(E(l.SellerName)).Append("</td>")
              .Append("<td>").Append(E(l.SellerAddress)).Append("</td>")
              .Append("<td>&nbsp;</td>") // CCCD ghi tay
              .Append("<td>").Append(E(l.ItemName)).Append("</td>")
              .Append("<td class=\"r\">").Append(l.QuantityKg.ToString("#,##0.###", ViNumber)).Append("</td>")
              .Append("<td class=\"r\">").Append(l.UnitPrice.ToString("#,##0.##", ViNumber)).Append("</td>")
              .Append("<td class=\"r\">").Append(l.Amount.ToString("#,##0", ViNumber)).Append("</td></tr>");
        }
        sb.Append("<tr><td colspan=\"8\" class=\"r\"><b>Tổng cộng</b></td><td class=\"r\"><b>")
          .Append(s.TotalAmount.ToString("#,##0", ViNumber)).Append("</b></td></tr></tbody></table>");

        sb.Append("<p>Tổng số tiền bằng chữ: <i>").Append(E(VndAmountInWords.Read(s.TotalAmount))).Append("</i></p>");
        sb.Append("<div class=\"sign\"><div><b>Người lập bảng kê</b><br><i>(Ký, ghi rõ họ tên)</i><br><br><br>")
          .Append(E(s.PreparedByName)).Append("</div>")
          .Append("<div><b>Giám đốc</b><br><i>(Ký, đóng dấu, ghi rõ họ tên)</i></div></div>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string E(string? v) => string.IsNullOrEmpty(v) ? string.Empty : Encoder.Encode(v);

    private static string Blank(string? v) => string.IsNullOrWhiteSpace(v) ? "……………………………" : E(v.Trim());

    private static string FileSafe(string no) =>
        new(no.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
}
