using System;
using Shouldly;
using Xunit;

namespace Arily.Notifications;

public class TemplateRendererTests
{
    private static WeighingTicketMessageModel Model(string product = "Sau rieng Ri6", string trader = "Thuong lai Hai", string? link = null)
        => new("WT-001", product, 1500m, 265.5m, 1234.5m, 1234.5m, 1_000_000m, 1_234_500_000m,
            new DateTime(2026, 12, 29, 1, 5, 0, DateTimeKind.Utc), trader, link);

    [Fact]
    public void Money_Kg_And_Time_Use_Vietnamese_Format()
    {
        TemplateRenderer.FormatMoney(1_250_000m).ShouldBe("1.250.000đ");
        TemplateRenderer.FormatKg(1234.5m).ShouldBe("1.234,5 kg");
        // 01:05 UTC = 08:05 giờ Việt Nam.
        TemplateRenderer.FormatTime(new DateTime(2026, 12, 29, 1, 5, 0, DateTimeKind.Utc)).ShouldBe("08:05 29/12/2026");
    }

    [Fact]
    public void Zns_Params_Contain_Formatted_Values()
    {
        var p = TemplateRenderer.BuildZnsParams(Model());
        p["ticket_no"].ShouldBe("WT-001");
        p["net_kg"].ShouldBe("1.234,5 kg");
        p["total_amount"].ShouldBe("1.234.500.000đ");
        p["weighed_at"].ShouldBe("08:05 29/12/2026");
        p.ContainsKey("link").ShouldBeFalse();
    }

    [Fact]
    public void Sms_Is_Ascii_And_At_Most_160_Chars_With_Long_Names()
    {
        var longProduct = new string('A', 120) + " Sầu riêng";
        var longTrader = "Thương lái " + new string('B', 80);
        var sms = TemplateRenderer.RenderSms(Model(longProduct, longTrader, "https://x.vn/abc"));

        sms.Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.SmsMaxLength);
        sms.ShouldAllBe(c => c < 128);
        sms.ShouldContain("WT-001");
    }

    private static WeighingTicketMessageModel NoPriceModel()
        => new("WT-001", "Cafe", 1500m, 265.5m, 1234.5m, 1234.5m, null, null,
            new DateTime(2026, 12, 29, 1, 5, 0, DateTimeKind.Utc), "Hai", null);

    [Fact]
    public void Zns_Params_Show_Price_Not_Set_When_Price_Is_Null()
    {
        var p = TemplateRenderer.BuildZnsParams(NoPriceModel());
        p["unit_price"].ShouldBe("Chưa chốt giá");
        p["total_amount"].ShouldBe("Chưa chốt giá");
    }

    [Fact]
    public void Sms_Shows_No_Price_Text_When_Price_Is_Null()
    {
        var sms = TemplateRenderer.RenderSms(NoPriceModel());
        sms.ShouldContain("chua chot gia");
        sms.ShouldNotContain(" x ");
        sms.ShouldNotContain("0d");
    }

    [Fact]
    public void FormatTime_Handles_Local_And_Unspecified_Kinds()
    {
        var utc = new DateTime(2026, 12, 29, 1, 5, 0, DateTimeKind.Utc);
        TemplateRenderer.FormatTime(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)).ShouldBe("08:05 29/12/2026");
        TemplateRenderer.FormatTime(utc.ToLocalTime()).ShouldBe("08:05 29/12/2026");
    }

    [Fact]
    public void Sms_Short_Content_Is_Not_Trimmed()
    {
        var sms = TemplateRenderer.RenderSms(Model("Cafe", "Hai"));
        sms.ShouldContain("Cafe");
        sms.ShouldContain("Hai");
    }
}

public class NotificationBackoffTests
{
    [Fact]
    public void Delay_Increases_And_Is_Capped_At_30_Minutes()
    {
        NotificationBackoff.Delay(1).ShouldBe(TimeSpan.FromSeconds(15));
        NotificationBackoff.Delay(2).ShouldBe(TimeSpan.FromMinutes(1));
        NotificationBackoff.Delay(3).ShouldBe(TimeSpan.FromMinutes(5));
        NotificationBackoff.Delay(4).ShouldBe(TimeSpan.FromMinutes(30));
        NotificationBackoff.Delay(9).ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void Jitter_Stays_Within_20_Percent()
    {
        NotificationBackoff.Delay(3, 1).ShouldBe(TimeSpan.FromMinutes(6));
        NotificationBackoff.Delay(3, -1).ShouldBe(TimeSpan.FromMinutes(4));
        for (var i = 0; i < 50; i++)
        {
            var d = NotificationBackoff.RandomDelay(2);
            d.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(48));
            d.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(72));
        }
    }
}

public class NotificationPhoneNormalizerTests
{
    [Theory]
    [InlineData("0912345678", "+84912345678")]
    [InlineData("84912345678", "+84912345678")]
    [InlineData("+84 912 345 678", "+84912345678")]
    public void Valid_Numbers_Are_Normalized(string input, string expected)
    {
        PhoneNumberNormalizer.TryNormalize(input, out var e164).ShouldBeTrue();
        e164.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("0212345678")]
    [InlineData("abc")]
    public void Invalid_Numbers_Are_Rejected(string input)
    {
        PhoneNumberNormalizer.TryNormalize(input, out _).ShouldBeFalse();
    }
}
