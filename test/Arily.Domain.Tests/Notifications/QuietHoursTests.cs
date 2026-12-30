using System;
using Arily.Enums;
using Shouldly;
using Xunit;

namespace Arily.Notifications;

public class QuietHoursTests
{
    // Giờ VN = UTC + 7. Ngày 30/12/2026 giờ VN.
    private static DateTime Vn(int day, int hour, int minute = 0)
        => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    [Theory]
    [InlineData(20, 59, false)]
    [InlineData(21, 0, true)]
    [InlineData(23, 30, true)]
    [InlineData(2, 0, true)]
    [InlineData(5, 59, true)]
    [InlineData(6, 0, false)]
    [InlineData(12, 0, false)]
    public void IsQuiet_Default_Window_21_To_06(int hour, int minute, bool expected)
    {
        QuietHours.IsQuiet(Vn(30, hour, minute)).ShouldBe(expected);
    }

    [Fact]
    public void IsQuiet_Treats_Unspecified_Kind_As_Utc()
    {
        // 15:00 UTC = 22:00 VN, bất kể múi giờ máy.
        QuietHours.IsQuiet(new DateTime(2026, 12, 30, 15, 0, 0, DateTimeKind.Unspecified)).ShouldBeTrue();
        QuietHours.IsQuiet(new DateTime(2026, 12, 30, 5, 0, 0, DateTimeKind.Unspecified)).ShouldBeFalse();
    }

    [Fact]
    public void NextAllowed_At_23_30_Is_06_00_Next_Day()
    {
        QuietHours.NextAllowedUtc(Vn(30, 23, 30)).ShouldBe(Vn(31, 6));
    }

    [Fact]
    public void NextAllowed_At_02_00_Is_06_00_Same_Day()
    {
        QuietHours.NextAllowedUtc(Vn(30, 2)).ShouldBe(Vn(30, 6));
    }

    [Fact]
    public void NextAllowed_At_21_00_Is_06_00_Next_Day()
    {
        QuietHours.NextAllowedUtc(Vn(30, 21)).ShouldBe(Vn(31, 6));
    }

    [Fact]
    public void NextAllowed_At_05_59_Is_06_00_Same_Day()
    {
        QuietHours.NextAllowedUtc(Vn(30, 5, 59)).ShouldBe(Vn(30, 6));
    }

    [Theory]
    [InlineData(20, 59)]
    [InlineData(6, 0)]
    [InlineData(12, 0)]
    public void NextAllowed_Outside_Quiet_Returns_Same_Moment(int hour, int minute)
    {
        var t = Vn(30, hour, minute);
        QuietHours.NextAllowedUtc(t).ShouldBe(t);
    }

    [Fact]
    public void NextAllowed_Result_Is_Utc_Kind()
    {
        QuietHours.NextAllowedUtc(Vn(30, 23)).Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public void Window_Not_Crossing_Midnight_Works()
    {
        var s = new QuietHoursSettings(true, 12, 14);
        QuietHours.IsQuiet(Vn(30, 11, 59), s).ShouldBeFalse();
        QuietHours.IsQuiet(Vn(30, 12), s).ShouldBeTrue();
        QuietHours.IsQuiet(Vn(30, 13, 59), s).ShouldBeTrue();
        QuietHours.IsQuiet(Vn(30, 14), s).ShouldBeFalse();
        QuietHours.NextAllowedUtc(Vn(30, 13), s).ShouldBe(Vn(30, 14));
    }

    [Fact]
    public void Disabled_Is_Never_Quiet_And_Does_Not_Shift()
    {
        var s = new QuietHoursSettings(false, 21, 6);
        var t = Vn(30, 23);
        QuietHours.IsQuiet(t, s).ShouldBeFalse();
        QuietHours.NextAllowedUtc(t, s).ShouldBe(t);
    }

    [Theory]
    [InlineData(21, 21)]
    [InlineData(-1, 6)]
    [InlineData(21, 24)]
    public void Invalid_Or_Empty_Window_Is_Never_Quiet(int start, int end)
    {
        QuietHours.IsQuiet(Vn(30, 23), new QuietHoursSettings(true, start, end)).ShouldBeFalse();
    }

    [Fact]
    public void DeferUntil_Keeps_AttemptCount_Releases_Lock_And_Moves_NextAttempt()
    {
        var o = NewOutbox();
        var now = new DateTime(2026, 12, 30, 15, 0, 0, DateTimeKind.Utc);
        o.Claim(now, TimeSpan.FromMinutes(2));
        o.Status.ShouldBe(NotificationStatus.Sending);

        var at = now.AddHours(8);
        o.DeferUntil(at);

        o.Status.ShouldBe(NotificationStatus.Pending);
        o.AttemptCount.ShouldBe(0);
        o.LockedUntil.ShouldBeNull();
        o.NextAttemptAt.ShouldBe(at);
        o.LastError.ShouldBeNull();
    }

    [Fact]
    public void DeferUntil_Rejects_Terminal_Status()
    {
        var o = NewOutbox();
        o.MarkSent(DateTime.UtcNow, "m");
        Should.Throw<InvalidOperationException>(() => o.DeferUntil(DateTime.UtcNow.AddHours(1)));
    }

    private static NotificationOutbox NewOutbox() => NotificationOutbox.Create(
        Guid.NewGuid(), null, Guid.NewGuid(), "key", NotificationChannel.ZaloZns,
        NotificationOutbox.TemplateWeighingTicketV1, 1, NotificationOutbox.SubjectWeighingTicket,
        Guid.NewGuid(), Guid.NewGuid(), "enc", new string('a', NotificationOutbox.RecipientHashLength),
        "090****678", "{}", 3, DateTime.UtcNow);
}
