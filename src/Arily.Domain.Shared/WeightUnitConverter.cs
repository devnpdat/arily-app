using System;
using System.Globalization;
using Arily.Enums;
using Volo.Abp;

namespace Arily;

/// <summary>Quy đổi và hiển thị khối lượng theo đơn vị quen dùng ở VN (kg, yến, tạ, tấn). Chỉ dùng decimal.</summary>
public static class WeightUnitConverter
{
    /// <summary>Số chữ số thập phân tối đa của kg (khớp cột numeric(18,3)).</summary>
    public const int MaxKgDecimals = 3;

    // Tự dựng định dạng vi-VN (dấu phẩy thập phân, dấu chấm hàng nghìn) để không phụ thuộc ICU/InvariantGlobalization.
    private static readonly NumberFormatInfo ViNumberFormat = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        NumberGroupSizes = new[] { 3 }
    };

    /// <summary>Số kg trong một đơn vị.</summary>
    public static int KgPerUnit(WeightUnit unit) => unit switch
    {
        WeightUnit.Kg => 1,
        WeightUnit.Yen => 10,
        WeightUnit.Ta => 100,
        WeightUnit.Tan => 1000,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Đơn vị khối lượng không hợp lệ.")
    };

    /// <summary>Tên đơn vị tiếng Việt dùng khi hiển thị.</summary>
    public static string UnitName(WeightUnit unit) => unit switch
    {
        WeightUnit.Kg => "kg",
        WeightUnit.Yen => "yến",
        WeightUnit.Ta => "tạ",
        WeightUnit.Tan => "tấn",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Đơn vị khối lượng không hợp lệ.")
    };

    /// <summary>
    /// Quy đổi sang kg bằng phép nhân chính xác. Kết quả quá 3 chữ số thập phân thì ném
    /// <see cref="ArilyDomainErrorCodes.WeightTooPrecise"/>, không làm tròn ngầm.
    /// </summary>
    public static decimal ToKg(decimal value, WeightUnit unit)
    {
        var kg = value * KgPerUnit(unit);
        if (decimal.Round(kg, MaxKgDecimals) != kg)
            throw new BusinessException(ArilyDomainErrorCodes.WeightTooPrecise);
        return kg;
    }

    /// <summary>Quy đổi từ kg sang đơn vị. Chia cho 1, 10, 100, 1000 nên chính xác với kg có ≤ 3 chữ số thập phân.</summary>
    public static decimal FromKg(decimal kg, WeightUnit unit) => kg / KgPerUnit(unit);

    /// <summary>
    /// Chuỗi hiển thị vi-VN theo đơn vị đã nhập, vd "12,5 tạ (1.250 kg)"; đơn vị kg: "1.250 kg".
    /// Bỏ số 0 thừa ở phần thập phân.
    /// </summary>
    public static string Format(decimal kg, WeightUnit unit)
    {
        var kgText = kg.ToString("#,##0.###", ViNumberFormat) + " kg";
        if (unit == WeightUnit.Kg)
            return kgText;

        var inUnit = FromKg(kg, unit).ToString("#,##0.######", ViNumberFormat);
        return $"{inUnit} {UnitName(unit)} ({kgText})";
    }
}
