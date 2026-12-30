using System;

namespace Arily.Notifications;

/// <summary>Cấu hình giờ yên lặng (giờ Việt Nam). Giờ không hợp lệ hoặc Start == End nghĩa là không có giờ yên lặng.</summary>
public sealed record QuietHoursSettings(bool Enabled, int StartHour, int EndHour)
{
    public static readonly QuietHoursSettings Default = new(true, 21, 6);

    public bool IsEffective =>
        Enabled && StartHour is >= 0 and <= 23 && EndHour is >= 0 and <= 23 && StartHour != EndHour;
}

/// <summary>
/// Giờ yên lặng cho tin gửi nông dân. Giờ Việt Nam = UTC+7 cố định (không DST), không dùng TimeZoneInfo của máy.
/// Khoảng yên lặng là [StartHour, EndHour) và có thể vắt qua nửa đêm (21 → 6).
/// </summary>
public static class QuietHours
{
    public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static bool IsQuiet(DateTime utcNow) => IsQuiet(utcNow, QuietHoursSettings.Default);

    public static bool IsQuiet(DateTime utcNow, QuietHoursSettings settings)
    {
        if (!settings.IsEffective)
            return false;

        var hour = ToVietnam(utcNow).Hour;
        return settings.StartHour > settings.EndHour
            ? hour >= settings.StartHour || hour < settings.EndHour
            : hour >= settings.StartHour && hour < settings.EndHour;
    }

    public static DateTime NextAllowedUtc(DateTime utcNow) => NextAllowedUtc(utcNow, QuietHoursSettings.Default);

    /// <summary>Trả chính thời điểm đó nếu không yên lặng; ngược lại trả EndHour (giờ VN) gần nhất sau đó, Kind = Utc.</summary>
    public static DateTime NextAllowedUtc(DateTime utcNow, QuietHoursSettings settings)
    {
        var utc = ToUtc(utcNow);
        if (!IsQuiet(utc, settings))
            return utc;

        var vn = utc.Add(VietnamOffset);
        var candidate = vn.Date.AddHours(settings.EndHour);
        if (candidate <= vn)
            candidate = candidate.AddDays(1);

        return DateTime.SpecifyKind(candidate - VietnamOffset, DateTimeKind.Utc);
    }

    /// <summary>Kind Unspecified được coi là UTC (Clock.Now của ABP đặt Kind = Utc), Local đổi về UTC.</summary>
    private static DateTime ToUtc(DateTime value) => value.Kind == DateTimeKind.Local
        ? value.ToUniversalTime()
        : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime ToVietnam(DateTime value) => ToUtc(value).Add(VietnamOffset);
}
