using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Arily.Enums;
using Arily.Privacy;
using Arily.Scales;

namespace Arily.Collection.Receipts;

public enum ReceiptAlign
{
    Left = 0,
    Center = 1
}

/// <summary>Một dòng in. Text luôn ≤ bề rộng khổ giấy (đếm theo ký tự sau Normalize FormC).</summary>
public sealed record ReceiptLine(string Text, ReceiptAlign Align = ReceiptAlign.Left, bool Bold = false);

/// <summary>Dữ liệu đầu vào dựng phiếu in. Số liệu khối lượng luôn là kg.</summary>
public sealed class WeighingTicketReceiptData
{
    public string? TraderName { get; init; }
    public string TicketNo { get; init; } = string.Empty;
    /// <summary>Thời điểm cân, UTC (AbpClock chạy UTC).</summary>
    public DateTime WeighedAtUtc { get; init; }
    public string? FarmerName { get; init; }
    /// <summary>SĐT gốc; builder tự che bằng <see cref="PiiMasker"/>.</summary>
    public string? FarmerPhone { get; init; }
    public string? ProductName { get; init; }
    public WeightUnit InputUnit { get; init; } = WeightUnit.Kg;
    public decimal GrossWeightKg { get; init; }
    public decimal TareWeightKg { get; init; }
    public decimal NetWeightKg { get; init; }
    public decimal? ImpurityPercent { get; init; }
    public decimal ImpurityKg { get; init; }
    public decimal? MoisturePercent { get; init; }
    public decimal MoistureKg { get; init; }
    public decimal PayableWeightKg { get; init; }
    /// <summary>Đơn giá VND/kg; null hoặc ≤ 0 nghĩa là chưa chốt giá.</summary>
    public decimal? UnitPriceVnd { get; init; }
    public string? ScaleCode { get; init; }
    public DateOnly? ScaleVerificationExpiresAt { get; init; }
}

/// <summary>Dựng các dòng phiếu cân cho khổ 58 mm (32 ký tự) hoặc 80 mm (48 ký tự). Hàm thuần, không DI.</summary>
public static class WeighingTicketReceiptBuilder
{
    public const int Width58 = 32;
    public const int Width80 = 48;
    private const int VietnamUtcOffsetHours = 7;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Số ký tự mỗi dòng theo khổ giấy (mm). Chỉ nhận 58 hoặc 80.</summary>
    public static int WidthFor(int paperMm) => paperMm switch
    {
        58 => Width58,
        80 => Width80,
        _ => throw new ArgumentOutOfRangeException(nameof(paperMm), paperMm, "Khổ giấy chỉ hỗ trợ 58 hoặc 80 mm.")
    };

    public static IReadOnlyList<ReceiptLine> Build(WeighingTicketReceiptData d, int paperMm)
    {
        var w = WidthFor(paperMm);
        var lines = new List<ReceiptLine>();
        var unit = d.InputUnit;

        void Centered(string text, bool bold = false)
        {
            foreach (var part in Wrap(text, w))
                lines.Add(new ReceiptLine(part, ReceiptAlign.Center, bold));
        }
        void Pair(string left, string right, bool bold = false)
        {
            foreach (var part in LeftRight(left, right, w))
                lines.Add(new ReceiptLine(part, ReceiptAlign.Left, bold));
        }
        void Rule() => lines.Add(new ReceiptLine(new string('-', w)));

        if (!string.IsNullOrWhiteSpace(d.TraderName))
            Centered(d.TraderName!.Trim(), bold: true);
        Centered("PHIẾU CÂN", bold: true);
        Rule();

        var vn = DateTime.SpecifyKind(d.WeighedAtUtc, DateTimeKind.Utc).AddHours(VietnamUtcOffsetHours);
        Pair("Số phiếu:", d.TicketNo);
        Pair("Ngày giờ:", vn.ToString("dd/MM/yyyy HH:mm", Inv));
        Pair("Nông dân:", d.FarmerName ?? "-");
        if (!string.IsNullOrWhiteSpace(d.FarmerPhone))
            Pair("SĐT:", PiiMasker.MaskPhone(d.FarmerPhone) ?? string.Empty);
        Pair("Sản phẩm:", d.ProductName ?? "-");
        Rule();

        Pair("Cân tổng:", WeightUnitConverter.Format(d.GrossWeightKg, unit));
        Pair("Cân bì:", WeightUnitConverter.Format(d.TareWeightKg, unit));
        Pair("Cân tịnh:", WeightUnitConverter.Format(d.NetWeightKg, unit));
        if (d.ImpurityPercent != null)
            Pair($"Tạp chất {Percent(d.ImpurityPercent.Value)}:", "-" + WeightUnitConverter.Format(d.ImpurityKg, unit));
        if (d.MoisturePercent != null)
            Pair($"Độ ẩm {Percent(d.MoisturePercent.Value)}:", "-" + WeightUnitConverter.Format(d.MoistureKg, unit));
        Pair("Tính tiền:", WeightUnitConverter.Format(d.PayableWeightKg, unit), bold: true);
        Rule();

        if (d.UnitPriceVnd is { } price && price > 0)
        {
            Pair("Đơn giá:", Money(price) + "/kg");
            Pair("Thành tiền:", Money(d.PayableWeightKg * price), bold: true);
        }
        else
        {
            Pair("Thành tiền:", "Chưa chốt giá", bold: true);
        }
        Rule();

        if (!string.IsNullOrWhiteSpace(d.ScaleCode))
        {
            Pair("Cân số:", d.ScaleCode!);
            if (d.ScaleVerificationExpiresAt is { } expires)
            {
                Pair("Hạn kiểm định:", expires.ToString("dd/MM/yyyy", Inv));
                var status = Scale.GetVerificationStatus(expires, DateOnly.FromDateTime(vn));
                if (status == ScaleVerificationStatus.Expired)
                    Centered("CẢNH BÁO: CÂN HẾT HẠN KIỂM ĐỊNH", bold: true);
            }
            Rule();
        }

        // Ký tên hai bên: mỗi bên nửa bề rộng.
        var half = w / 2;
        lines.Add(new ReceiptLine(CenterIn("Nông dân", half) + CenterIn("Thương lái", w - half), ReceiptAlign.Left, true));
        lines.Add(new ReceiptLine(CenterIn("(Ký tên)", half) + CenterIn("(Ký tên)", w - half)));
        lines.Add(new ReceiptLine(string.Empty));
        lines.Add(new ReceiptLine(string.Empty));
        lines.Add(new ReceiptLine(string.Empty));

        return lines;
    }

    /// <summary>Xuống dòng theo từ; từ dài hơn bề rộng thì cắt cứng. Đếm ký tự sau FormC.</summary>
    public static List<string> Wrap(string text, int width)
    {
        var result = new List<string>();
        var normalized = (text ?? string.Empty).Normalize(NormalizationForm.FormC);
        var current = new StringBuilder();

        foreach (var word in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            while (w.Length > width)
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
                result.Add(w[..width]);
                w = w[width..];
            }

            if (current.Length == 0)
                current.Append(w);
            else if (current.Length + 1 + w.Length <= width)
                current.Append(' ').Append(w);
            else
            {
                result.Add(current.ToString());
                current.Clear().Append(w);
            }
        }

        if (current.Length > 0)
            result.Add(current.ToString());
        if (result.Count == 0)
            result.Add(string.Empty);
        return result;
    }

    /// <summary>Nhãn căn trái, giá trị căn phải. Không vừa một dòng thì nhãn một dòng, giá trị căn phải ở dòng dưới.</summary>
    public static List<string> LeftRight(string left, string right, int width)
    {
        var l = (left ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();
        var r = (right ?? string.Empty).Normalize(NormalizationForm.FormC).Trim();

        if (l.Length + 1 + r.Length <= width)
            return new List<string> { l + new string(' ', width - l.Length - r.Length) + r };

        var result = Wrap(l, width);
        foreach (var part in Wrap(r, width))
            result.Add(part.PadLeft(width));
        return result;
    }

    private static string CenterIn(string text, int width)
    {
        var t = text.Normalize(NormalizationForm.FormC);
        if (t.Length > width)
            t = t[..width];
        var left = (width - t.Length) / 2;
        return (new string(' ', left) + t).PadRight(width);
    }

    private static string Percent(decimal v) => v.ToString("0.##", Inv).Replace('.', ',') + "%";

    /// <summary>Tiền VND làm tròn sẵn có (VndMoney), định dạng giống trang nông dân: 1.250.000đ.</summary>
    private static string Money(decimal vnd)
    {
        var rounded = VndMoney.Round(vnd);
        var s = Math.Abs(rounded).ToString("N0", Inv).Replace(',', '.');
        return (rounded < 0 ? "-" : string.Empty) + s + "đ";
    }
}
