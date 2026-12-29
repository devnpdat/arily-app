using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Arily.Enums;

namespace Arily.Notifications;

/// <summary>Dữ liệu đưa vào template. Không chứa PII ngoài tên gọi. PayableKg là phần thêm so với spec (khối lượng tính tiền).</summary>
public record WeighingTicketMessageModel(
    string TicketNo,
    string ProductName,
    decimal GrossKg,
    decimal TareKg,
    decimal NetKg,
    decimal PayableKg,
    decimal? UnitPrice,
    decimal? TotalAmount,
    DateTime WeighedAt,
    string TraderDisplayName,
    string? ShortLink);

/// <summary>Dữ liệu template link công nợ (P1-02b). Url chứa token nên không được log.</summary>
public record DebtLinkMessageModel(string TraderDisplayName, string Url, DateTime ExpiresAt);

/// <summary>
/// Dữ liệu template kết quả khiếu nại (P1-03c). Không chứa token/link. Reason là lý do ngắn thương lái nhập, có thể chứa dữ liệu cá nhân: không log.
/// </summary>
public record DisputeResultMessageModel(
    string DisputeNo,
    DisputeOutcome Outcome,
    decimal? AdjustmentAmount,
    string? Reason,
    string TraderDisplayName);

/// <summary>Dữ liệu template báo giá (P1-05b). Grade có thể rỗng. Không chứa PII.</summary>
public record PriceAlertMessageModel(
    string TraderDisplayName,
    string ProductName,
    string Grade,
    decimal PricePerKg,
    DateOnly EffectiveDate);

/// <summary>Dữ liệu template giá hẹn đã gửi (P3-04b). Url null thì bỏ khoá "link".</summary>
public record PriceCommitmentSentMessageModel(
    string No,
    string ProductName,
    decimal PricePerKg,
    DateOnly HarvestFrom,
    DateOnly HarvestTo,
    string? Url);

/// <summary>Dữ liệu template giá hẹn bị huỷ (P3-04b).</summary>
public record PriceCommitmentCancelledMessageModel(string No, string? Reason);

/// <summary>Định dạng nội dung thông báo (P1-01 §4.4): tiền 1.250.000đ, kg 1.234,5 kg, giờ HH:mm dd/MM/yyyy giờ Việt Nam.</summary>
public static class TemplateRenderer
{
    public const int SmsMaxLength = 160;
    private const int MinNameLength = 3;
    public const string PriceNotSetText = "Chưa chốt giá";

    // Việt Nam không có giờ mùa hè: cố định UTC+7, không phụ thuộc dữ liệu múi giờ của hệ điều hành.
    private static readonly TimeSpan VnOffset = TimeSpan.FromHours(7);

    public static string FormatMoney(decimal amount) => FormatNumber(VndMoney.Round(amount), "#,##0") + "đ";

    public static string FormatKg(decimal kg) => FormatNumber(kg, "#,##0.##") + " kg";

    public static string FormatTime(DateTime utc) => ToVn(utc).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static DateTime ToVn(DateTime value)
    {
        // Local -> đổi sang UTC; Unspecified coi là UTC (ABP Clock đã cấu hình Kind = Utc).
        var utc = value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return utc.Add(VnOffset);
    }

    /// <summary>Số kiểu Việt Nam: chấm ngăn nghìn, phẩy thập phân.</summary>
    private static string FormatNumber(decimal value, string format)
    {
        var s = value.ToString(format, CultureInfo.InvariantCulture);
        return s.Replace(",", "\u0001").Replace(".", ",").Replace("\u0001", ".");
    }

    /// <summary>Tham số cho template ZNS. Tên khoá phải khớp mẫu đã đăng ký với Zalo (cần kiểm chứng khi đăng ký mẫu).</summary>
    public static Dictionary<string, string> BuildZnsParams(WeighingTicketMessageModel m)
    {
        var p = new Dictionary<string, string>
        {
            ["ticket_no"] = m.TicketNo,
            ["product_name"] = m.ProductName,
            ["net_kg"] = FormatKg(m.NetKg),
            ["payable_kg"] = FormatKg(m.PayableKg),
            ["unit_price"] = m.UnitPrice.HasValue ? FormatMoney(m.UnitPrice.Value) : PriceNotSetText,
            ["total_amount"] = m.TotalAmount.HasValue ? FormatMoney(m.TotalAmount.Value) : PriceNotSetText,
            ["weighed_at"] = FormatTime(m.WeighedAt),
            ["trader_name"] = m.TraderDisplayName
        };
        if (!string.IsNullOrWhiteSpace(m.ShortLink))
            p["link"] = m.ShortLink!;
        return p;
    }

    /// <summary>Ngày dd/MM/yyyy theo giờ Việt Nam (link hết hạn lúc 18:00 UTC vẫn là ngày hôm sau ở VN).</summary>
    public static string FormatDate(DateTime utc) => ToVn(utc).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Tham số ZNS link công nợ. Tên khoá phải khớp mẫu đăng ký với Zalo (cần kiểm chứng).</summary>
    public static Dictionary<string, string> BuildDebtLinkZnsParams(DebtLinkMessageModel m) => new()
    {
        ["trader_name"] = m.TraderDisplayName,
        ["link"] = m.Url,
        ["expire_date"] = FormatDate(m.ExpiresAt)
    };

    /// <summary>Giá kiểu vi-VN: "45.500 đ/kg".</summary>
    public static string FormatPricePerKg(decimal price) => FormatNumber(VndMoney.Round(price), "#,##0") + " đ/kg";

    public static string FormatDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public const int CancelReasonMaxLength = 100;

    /// <summary>Tham số ZNS giá hẹn đã gửi. Tên khoá phải khớp mẫu đăng ký với Zalo (cần kiểm chứng).</summary>
    public static Dictionary<string, string> BuildPriceCommitmentSentZnsParams(PriceCommitmentSentMessageModel m)
    {
        var p = new Dictionary<string, string>
        {
            ["commitment_no"] = m.No,
            ["product_name"] = m.ProductName,
            ["price"] = FormatPricePerKg(m.PricePerKg),
            ["harvest_range"] = FormatDate(m.HarvestFrom) + " - " + FormatDate(m.HarvestTo)
        };
        if (!string.IsNullOrWhiteSpace(m.Url))
            p["link"] = m.Url!;
        return p;
    }

    /// <summary>Tham số ZNS giá hẹn bị huỷ. Lý do cắt 100 ký tự; rỗng thì bỏ khoá "reason".</summary>
    public static Dictionary<string, string> BuildPriceCommitmentCancelledZnsParams(PriceCommitmentCancelledMessageModel m)
    {
        var p = new Dictionary<string, string> { ["commitment_no"] = m.No };
        var reason = m.Reason?.Trim();
        if (!string.IsNullOrEmpty(reason))
            p["reason"] = reason.Length <= CancelReasonMaxLength ? reason : reason[..CancelReasonMaxLength];
        return p;
    }

    /// <summary>Tham số ZNS báo giá. Tên khoá phải khớp mẫu đăng ký với Zalo (cần kiểm chứng). Hạng rỗng thì bỏ khoá "grade".</summary>
    public static Dictionary<string, string> BuildPriceAlertZnsParams(PriceAlertMessageModel m)
    {
        var p = new Dictionary<string, string>
        {
            ["trader_name"] = m.TraderDisplayName,
            ["product_name"] = m.ProductName,
            ["price"] = FormatPricePerKg(m.PricePerKg),
            ["effective_date"] = FormatDate(m.EffectiveDate)
        };
        if (!string.IsNullOrWhiteSpace(m.Grade))
            p["grade"] = m.Grade;
        return p;
    }

    /// <summary>SMS không dấu, tối đa 160 ký tự, giá dạng "45.500 d/kg". Cắt tên hàng rồi tên thương lái nếu dài.</summary>
    public static string RenderPriceAlertSms(PriceAlertMessageModel m)
    {
        var trader = RemoveDiacritics(m.TraderDisplayName).Trim();
        var product = RemoveDiacritics(m.ProductName).Trim();
        var grade = RemoveDiacritics(m.Grade).Trim();
        var price = FormatNumber(VndMoney.Round(m.PricePerKg), "#,##0") + " d/kg";
        var date = m.EffectiveDate.ToString("dd/MM", CultureInfo.InvariantCulture);

        string Build() =>
            $"{trader}: gia {product}{(grade.Length == 0 ? "" : " " + grade)} ngay {date} la {price}";

        var text = Build();
        if (text.Length > SmsMaxLength)
        {
            product = Shrink(product, text.Length - SmsMaxLength);
            text = Build();
        }
        if (text.Length > SmsMaxLength)
        {
            trader = Shrink(trader, text.Length - SmsMaxLength);
            text = Build();
        }
        return text.Length > SmsMaxLength ? text[..SmsMaxLength] : text;
    }

    /// <summary>Nội dung có dấu (ZNS xem trước, bản in).</summary>
    public static string RenderDebtLinkText(DebtLinkMessageModel m)
        => $"Thương lái {m.TraderDisplayName} gửi bác link xem công nợ: {m.Url}. Link hết hạn {FormatDate(m.ExpiresAt)}.";

    /// <summary>SMS không dấu. Chỉ cắt tên thương lái khi quá 160 ký tự; không bao giờ cắt link (link cụt thì vô dụng).</summary>
    public static string RenderDebtLinkSms(DebtLinkMessageModel m)
    {
        var trader = RemoveDiacritics(m.TraderDisplayName).Trim();
        string Build() => $"Thuong lai {trader} gui bac link xem cong no: {m.Url}. Link het han {FormatDate(m.ExpiresAt)}.";
        var text = Build();
        if (text.Length > SmsMaxLength)
        {
            trader = Shrink(trader, text.Length - SmsMaxLength);
            text = Build();
        }
        return text;
    }

    /// <summary>SMS không dấu, tối đa 160 ký tự. Cắt tên hàng, rồi tên thương lái, rồi bỏ link, cuối cùng cắt cứng.</summary>
    public static string RenderSms(WeighingTicketMessageModel m)
    {
        var trader = RemoveDiacritics(m.TraderDisplayName).Trim();
        var product = RemoveDiacritics(m.ProductName).Trim();
        var ticketNo = RemoveDiacritics(m.TicketNo).Trim();
        var link = string.IsNullOrWhiteSpace(m.ShortLink) ? null : m.ShortLink!.Trim();
        var kg = FormatNumber(m.PayableKg, "#,##0.##");
        var amount = m.UnitPrice.HasValue && m.TotalAmount.HasValue
            ? $" x {FormatNumber(VndMoney.Round(m.UnitPrice.Value), "#,##0")}d = {FormatNumber(VndMoney.Round(m.TotalAmount.Value), "#,##0")}d"
            : ", chua chot gia";
        var time = ToVn(m.WeighedAt).ToString("HH:mm dd/MM", CultureInfo.InvariantCulture);

        string Build() =>
            $"{trader}: Phieu can {ticketNo} {product} {kg}kg{amount} luc {time}"
            + (link == null ? "" : $". Xem: {link}");

        var text = Build();
        if (text.Length > SmsMaxLength)
        {
            product = Shrink(product, text.Length - SmsMaxLength);
            text = Build();
        }
        if (text.Length > SmsMaxLength)
        {
            trader = Shrink(trader, text.Length - SmsMaxLength);
            text = Build();
        }
        if (text.Length > SmsMaxLength && link != null)
        {
            link = null;
            text = Build();
        }
        return text.Length > SmsMaxLength ? text[..SmsMaxLength] : text;
    }

    public const int DisputeReasonMaxLength = 100;

    /// <summary>Lý do ngắn: gộp xuống dòng/khoảng trắng thành 1 dấu cách, cắt ≤ 100 ký tự.</summary>
    public static string ShortenDisputeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return string.Empty;
        var flat = string.Join(' ', reason.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= DisputeReasonMaxLength ? flat : flat[..DisputeReasonMaxLength].TrimEnd();
    }

    public static string DisputeOutcomeText(DisputeOutcome outcome) => outcome switch
    {
        DisputeOutcome.Accepted => "chấp nhận",
        DisputeOutcome.PartiallyAccepted => "điều chỉnh",
        DisputeOutcome.Rejected => "từ chối",
        _ => "đã xử lý"
    };

    private static decimal? PositiveAmount(decimal? amount)
        => amount.HasValue && VndMoney.Round(amount.Value) > 0 ? VndMoney.Round(amount.Value) : null;

    /// <summary>Tham số ZNS kết quả khiếu nại. Tên khoá phải khớp mẫu đăng ký với Zalo (cần kiểm chứng). Không có link.</summary>
    public static Dictionary<string, string> BuildDisputeResultZnsParams(DisputeResultMessageModel m)
    {
        var p = new Dictionary<string, string>
        {
            ["dispute_no"] = m.DisputeNo,
            ["result"] = DisputeOutcomeText(m.Outcome),
            ["trader_name"] = m.TraderDisplayName
        };
        var amount = PositiveAmount(m.AdjustmentAmount);
        if (amount.HasValue)
            p["adjust_amount"] = FormatMoney(amount.Value);
        var reason = ShortenDisputeReason(m.Reason);
        if (reason.Length > 0)
            p["reason"] = reason;
        return p;
    }

    /// <summary>
    /// SMS không dấu, tối đa 160 ký tự. Cắt lý do trước (rồi bỏ hẳn), sau đó mới cắt tên thương lái.
    /// Không bao giờ cắt số khiếu nại và số tiền.
    /// </summary>
    public static string RenderDisputeResultSms(DisputeResultMessageModel m)
    {
        var trader = RemoveDiacritics(m.TraderDisplayName).Trim();
        var no = RemoveDiacritics(m.DisputeNo).Trim();
        var result = RemoveDiacritics(DisputeOutcomeText(m.Outcome));
        var amount = PositiveAmount(m.AdjustmentAmount);
        var amountText = amount.HasValue ? $", so tien {FormatNumber(amount.Value, "#,##0")}d" : string.Empty;
        var reason = RemoveDiacritics(ShortenDisputeReason(m.Reason));

        string Build() =>
            $"{trader}: khieu nai {no} da xu ly: {result}{amountText}."
            + (reason.Length == 0 ? string.Empty : $" Ly do: {reason}.")
            + " Mo lai link cong no da nhan de xem/phan hoi.";

        var text = Build();
        if (text.Length > SmsMaxLength && reason.Length > 0)
        {
            reason = Shrink(reason, text.Length - SmsMaxLength);
            text = Build();
        }
        if (text.Length > SmsMaxLength && reason.Length > 0)
        {
            reason = string.Empty;
            text = Build();
        }
        if (text.Length > SmsMaxLength)
        {
            trader = Shrink(trader, text.Length - SmsMaxLength);
            text = Build();
        }
        return text;
    }

    private static string Shrink(string value, int overflow)
    {
        var target = Math.Max(MinNameLength, value.Length - overflow);
        return target >= value.Length ? value : value[..target].TrimEnd();
    }

    public static string RemoveDiacritics(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            sb.Append(ch switch { 'đ' => 'd', 'Đ' => 'D', _ => ch });
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
