using System;

namespace Arily.Crm;

/// <summary>"Hôm nay" theo giờ Việt Nam (UTC+7, không có DST) để so hạn chứng nhận.</summary>
public static class VietnamDate
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    /// <summary><paramref name="now"/> có Kind Unspecified được coi là UTC (không phụ thuộc múi giờ máy).</summary>
    public static DateOnly Today(DateTime now)
    {
        var utc = now.Kind switch
        {
            DateTimeKind.Local => now.ToUniversalTime(),
            _ => DateTime.SpecifyKind(now, DateTimeKind.Utc)
        };
        return DateOnly.FromDateTime(utc.Add(Offset));
    }
}
