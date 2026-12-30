using System;
using System.Globalization;
using Arily.Crm;
using Arily.Enums;
using Microsoft.Extensions.Configuration;

namespace Arily.Finance;

/// <summary>
/// Cảnh báo (không chặn) khi trả/tạm ứng tiền mặt từ ngưỡng phải có chứng từ thanh toán không dùng tiền mặt
/// (NĐ 320/2025/NĐ-CP: khoản chi từ 5 triệu đồng trở lên, tính theo lần hoặc tổng trong ngày với cùng người bán).
/// Hàm thuần + đọc cấu hình, không đụng DB. Kết quả chỉ trả về trong DTO, không lưu.
/// </summary>
public static class CashPaymentWarning
{
    public const string ThresholdConfigKey = "App:Payments:NonCashThresholdVnd";
    public const decimal DefaultThresholdVnd = 5_000_000m;

    /// <summary>Giá trị ≤ 0 nghĩa là tắt cảnh báo. Không cấu hình: dùng mặc định; không đọc được số: tắt.</summary>
    public static decimal ReadThreshold(IConfiguration configuration)
    {
        var raw = configuration[ThresholdConfigKey];
        if (string.IsNullOrWhiteSpace(raw)) return DefaultThresholdVnd;
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }

    /// <summary>Khoảng [startUtc, endUtc) của ngày giờ VN (UTC+7) chứa <paramref name="at"/>.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) VietnamDayRangeUtc(DateTime at)
    {
        var day = VietnamDate.Today(at);
        var start = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) - VietnamDate.Offset;
        return (start, start.AddDays(1));
    }

    /// <param name="sameDayCashBefore">Tổng khoản Cash đã lưu cùng tenant + cùng nông dân + cùng ngày VN, chưa gồm khoản này.</param>
    public static bool IsOverThreshold(PaymentMethod method, decimal amount, decimal sameDayCashBefore, decimal threshold)
    {
        if (threshold <= 0 || method != PaymentMethod.Cash) return false;
        return amount >= threshold || sameDayCashBefore + amount >= threshold;
    }
}
