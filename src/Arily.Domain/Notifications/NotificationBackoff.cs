using System;

namespace Arily.Notifications;

/// <summary>Chính sách thử lại: 15s, 1 phút, 5 phút, 30 phút (giữ ở 30 phút), nhiễu ±20%.</summary>
public static class NotificationBackoff
{
    public const int DefaultMaxAttempts = 5;
    public const double JitterRatio = 0.2;

    private static readonly TimeSpan[] Steps =
    {
        TimeSpan.FromSeconds(15),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30)
    };

    /// <param name="failedAttemptNo">Lần thử vừa thất bại (bắt đầu từ 1).</param>
    /// <param name="jitter">Trong [-1, 1]; 0 = không nhiễu (dùng cho test).</param>
    public static TimeSpan Delay(int failedAttemptNo, double jitter = 0)
    {
        var index = Math.Clamp(failedAttemptNo - 1, 0, Steps.Length - 1);
        jitter = Math.Clamp(jitter, -1d, 1d);
        return TimeSpan.FromTicks((long)(Steps[index].Ticks * (1 + JitterRatio * jitter)));
    }

    public static TimeSpan RandomDelay(int failedAttemptNo)
        => Delay(failedAttemptNo, Random.Shared.NextDouble() * 2 - 1);
}
