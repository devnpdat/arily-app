using System;
using System.Collections.Generic;

namespace Arily.Inventory;

/// <summary>
/// Danh mục mã lý do hao hụt. Tên hiển thị lấy từ localization với key "LossReason:{mã}".
/// </summary>
public static class LossReasonCodes
{
    public const string Drying = "DRYING";
    public const string Moisture = "MOISTURE";
    public const string Spill = "SPILL";
    public const string Damaged = "DAMAGED";
    public const string Other = "OTHER";

    public static readonly IReadOnlyList<string> All = new[] { Drying, Moisture, Spill, Damaged, Other };

    private static readonly HashSet<string> Set = new(All, StringComparer.Ordinal);

    /// <summary>Khớp chính xác (phân biệt hoa thường).</summary>
    public static bool IsValid(string? code) => code != null && Set.Contains(code);

    public static string LocalizationKey(string code) => "LossReason:" + code;
}
