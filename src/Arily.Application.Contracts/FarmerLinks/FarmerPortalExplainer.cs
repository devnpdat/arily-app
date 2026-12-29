using System.Globalization;
using Arily.Enums;

namespace Arily.FarmerLinks;

/// <summary>Câu giải thích khoản trừ bằng lời đời thường cho nông dân (spec P1-03 §4.4).</summary>
public static class FarmerPortalExplainer
{
    public static PortalDeductionLine Explain(DeductionType type, decimal quantityKg, decimal? percent, string? note)
    {
        var kg = Kg(quantityKg);
        var pct = percent.HasValue ? Pct(percent.Value) : null;

        switch (type)
        {
            case DeductionType.Tare:
                return new PortalDeductionLine
                {
                    Label = "Trừ bì",
                    Explanation = $"Trừ {kg} là trọng lượng xe và bao đựng, không phải hàng của bác."
                };
            case DeductionType.Impurity:
                return new PortalDeductionLine
                {
                    Label = "Trừ tạp chất",
                    Explanation = pct != null
                        ? $"Hàng có {pct} tạp chất (lá, cành, đất…), trừ {kg}."
                        : $"Hàng có lẫn tạp chất (lá, cành, đất…), trừ {kg}."
                };
            case DeductionType.Moisture:
                return new PortalDeductionLine
                {
                    Label = "Trừ độ ẩm",
                    Explanation = pct != null
                        ? $"Hàng còn ẩm, độ ẩm đo được {pct} cao hơn mức chuẩn, trừ {kg}."
                        : $"Hàng còn ẩm cao hơn mức chuẩn, trừ {kg}."
                };
            case DeductionType.Loss:
                return new PortalDeductionLine
                {
                    Label = "Trừ hao hụt",
                    Explanation = $"Trừ {kg} do hao hụt khi cân và vận chuyển."
                };
            default:
                return new PortalDeductionLine
                {
                    Label = "Khoản trừ khác",
                    Explanation = string.IsNullOrWhiteSpace(note)
                        ? $"Trừ {kg}. Bác hỏi thương lái nếu chưa rõ."
                        : $"Trừ {kg}. {note.Trim()}"
                };
        }
    }

    private static string Kg(decimal v) => v.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + " kg";

    private static string Pct(decimal v) => v.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + "%";
}
