using System;
using System.Linq;
using System.Text;
using Arily.Collection.Receipts;
using Arily.Enums;
using Shouldly;
using Xunit;

namespace Arily.Collection;

public class WeighingTicketReceiptTests
{
    // 03:30 UTC = 10:30 giờ VN, cùng ngày.
    private static readonly DateTime WeighedUtc = new(2026, 12, 30, 3, 30, 0, DateTimeKind.Utc);

    private static WeighingTicketReceiptData Data(
        decimal? unitPrice = 12_500m,
        DateOnly? scaleExpires = null,
        string? farmerName = "Nguyễn Văn Đức") => new()
    {
        TraderName = "Cơ sở thu mua nông sản Hoàng Anh Đắk Lắk",
        TicketNo = "WT-2026-000123",
        WeighedAtUtc = WeighedUtc,
        FarmerName = farmerName,
        FarmerPhone = "0901234123",
        ProductName = "Cà phê nhân xô",
        InputUnit = WeightUnit.Ta,
        GrossWeightKg = 1250m,
        TareWeightKg = 50m,
        NetWeightKg = 1200m,
        ImpurityPercent = 1.5m,
        ImpurityKg = 18m,
        MoisturePercent = 14m,
        MoistureKg = 12m,
        PayableWeightKg = 1170m,
        UnitPriceVnd = unitPrice,
        ScaleCode = "CAN-01",
        ScaleVerificationExpiresAt = scaleExpires ?? new DateOnly(2027, 6, 30)
    };

    [Theory]
    [InlineData(58, 32)]
    [InlineData(80, 48)]
    public void No_Line_Exceeds_Width(int paperMm, int width)
    {
        var lines = WeighingTicketReceiptBuilder.Build(Data(farmerName: "Nguyễn Thị Thuỷ Tiên Phương Anh Hoàng Gia Bảo Trân"), paperMm);

        lines.ShouldNotBeEmpty();
        foreach (var line in lines)
            line.Text.Normalize(NormalizationForm.FormC).Length.ShouldBeLessThanOrEqualTo(width, line.Text);
    }

    [Fact]
    public void Decomposed_Diacritics_Are_Counted_As_Composed()
    {
        // "Đức" viết dạng tổ hợp rời (FormD) vẫn đếm 1 ký tự cho mỗi chữ có dấu.
        var decomposed = "Nguyễn Văn Đức".Normalize(NormalizationForm.FormD);
        var lines = WeighingTicketReceiptBuilder.LeftRight("Nông dân:", decomposed, 32);

        lines.Count.ShouldBe(1);
        lines[0].Length.ShouldBe(32);
    }

    [Fact]
    public void Unsupported_Paper_Width_Should_Throw()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => WeighingTicketReceiptBuilder.Build(Data(), 57));
    }

    [Fact]
    public void Phone_Is_Masked_And_Raw_Phone_Is_Absent()
    {
        var text = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(), 58).Select(x => x.Text));

        text.ShouldContain("090****123");
        text.ShouldNotContain("0901234123");
    }

    [Fact]
    public void Time_Is_Shown_In_Vietnam_Time()
    {
        var text = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(), 80).Select(x => x.Text));

        text.ShouldContain("30/12/2026 10:30");
    }

    [Fact]
    public void Weights_Show_Input_Unit_With_Kg()
    {
        var text = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(), 80).Select(x => x.Text));

        text.ShouldContain("12,5 tạ (1.250 kg)");
        text.ShouldContain("11,7 tạ (1.170 kg)");
    }

    [Fact]
    public void Price_Set_Shows_Unit_Price_And_Total()
    {
        var text = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(unitPrice: 12_500m), 80).Select(x => x.Text));

        text.ShouldContain("12.500đ/kg");
        text.ShouldContain("14.625.000đ"); // 1.170 kg × 12.500
        text.ShouldNotContain("Chưa chốt giá");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Price_Not_Set_Shows_Chua_Chot_Gia_Not_Zero(int? price)
    {
        decimal? p = price;
        var text = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(unitPrice: p), 58).Select(x => x.Text));

        text.ShouldContain("Chưa chốt giá");
        text.ShouldNotContain("0đ");
        text.ShouldNotContain("0 đ");
    }

    [Fact]
    public void Expired_Scale_Prints_Warning()
    {
        var expired = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(scaleExpires: new DateOnly(2026, 12, 29)), 58).Select(x => x.Text));
        var valid = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(scaleExpires: new DateOnly(2026, 12, 30)), 58).Select(x => x.Text));

        expired.ShouldContain("CẢNH BÁO");
        expired.ShouldContain("29/12/2026");
        valid.ShouldNotContain("CẢNH BÁO");
    }

    [Fact]
    public void Signature_Line_Has_Both_Parties()
    {
        var text = string.Join("\n", WeighingTicketReceiptBuilder.Build(Data(), 58).Select(x => x.Text));

        text.ShouldContain("Nông dân");
        text.ShouldContain("Thương lái");
    }

    [Fact]
    public void RemoveDiacritics_Handles_D_Stroke()
    {
        EscPosEncoder.RemoveDiacritics("Nguyễn Văn Đức").ShouldBe("Nguyen Van Duc");
        EscPosEncoder.RemoveDiacritics("đường Điện Biên").ShouldBe("duong Dien Bien");
    }

    [Fact]
    public void Encode_Starts_With_Init_And_Ends_With_Cut()
    {
        var lines = WeighingTicketReceiptBuilder.Build(Data(), 58);
        var bytes = EscPosEncoder.Encode(lines, ReceiptCharset.Unicode);

        bytes[0].ShouldBe((byte)0x1B);
        bytes[1].ShouldBe((byte)0x40);
        // GS V 66 0
        bytes.TakeLast(4).ToArray().ShouldBe(new byte[] { 0x1D, 0x56, 0x42, 0x00 });
    }

    [Fact]
    public void NoDiacritics_Output_Is_Pure_Ascii_And_Unicode_Keeps_Utf8()
    {
        var lines = new[] { new ReceiptLine("Nguyễn Văn Đức", ReceiptAlign.Center, true) };

        var ascii = EscPosEncoder.Encode(lines, ReceiptCharset.NoDiacritics);
        var utf8 = EscPosEncoder.Encode(lines, ReceiptCharset.Unicode);

        Encoding.ASCII.GetString(ascii).ShouldContain("Nguyen Van Duc");
        ascii.All(b => b < 0x80).ShouldBeTrue();
        Encoding.UTF8.GetString(utf8).ShouldContain("Nguyễn Văn Đức");
    }

    [Fact]
    public void Title_Is_Bold_And_Centered()
    {
        var bytes = EscPosEncoder.Encode(new[] { new ReceiptLine("PHIEU CAN", ReceiptAlign.Center, true) }, ReceiptCharset.Unicode);

        // ESC a 1, ESC E 1 ngay sau ESC @
        bytes.Skip(2).Take(6).ToArray().ShouldBe(new byte[] { 0x1B, 0x61, 0x01, 0x1B, 0x45, 0x01 });
    }
}
