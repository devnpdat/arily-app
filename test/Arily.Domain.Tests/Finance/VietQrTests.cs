using System.Collections.Generic;
using System.Linq;
using Arily.Finance.VietQr;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Finance;

public class VietQrTests
{
    [Fact]
    public void Crc16_Should_Match_Known_Check_Value()
    {
        // Giá trị chuẩn của CRC-16/CCITT-FALSE cho "123456789"
        VietQrPayloadBuilder.Crc16Ccitt("123456789").ShouldBe((ushort)0x29B1);
    }

    [Fact]
    public void Build_Should_Produce_Expected_Tags_And_Lengths()
    {
        var qr = VietQrPayloadBuilder.Build("970436", "0011001234567", 1_500_000m, "AR1234567890AB");

        var tags = ParseTlv(qr);
        tags.Select(x => x.Id).ToArray().ShouldBe(new[] { "00", "01", "38", "53", "54", "58", "62", "63" });
        tags.Single(x => x.Id == "00").Value.ShouldBe("01");
        tags.Single(x => x.Id == "01").Value.ShouldBe("12");
        tags.Single(x => x.Id == "53").Value.ShouldBe("704");
        tags.Single(x => x.Id == "54").Value.ShouldBe("1500000");
        tags.Single(x => x.Id == "58").Value.ShouldBe("VN");

        var merchant = ParseTlv(tags.Single(x => x.Id == "38").Value);
        merchant.Single(x => x.Id == "00").Value.ShouldBe("A000000727");
        merchant.Single(x => x.Id == "02").Value.ShouldBe("QRIBFTTA");
        var account = ParseTlv(merchant.Single(x => x.Id == "01").Value);
        account.Single(x => x.Id == "00").Value.ShouldBe("970436");
        account.Single(x => x.Id == "01").Value.ShouldBe("0011001234567");

        var additional = ParseTlv(tags.Single(x => x.Id == "62").Value);
        additional.Single(x => x.Id == "08").Value.ShouldBe("AR1234567890AB");

        // CRC tính trên toàn chuỗi kể cả "6304"
        var crc = tags.Single(x => x.Id == "63").Value;
        crc.Length.ShouldBe(4);
        qr[^8..^4].ShouldBe("6304");
        VietQrPayloadBuilder.Crc16Ccitt(qr[..^4]).ToString("X4").ShouldBe(crc);
    }

    [Fact]
    public void Build_Should_Match_Golden_Vector()
    {
        VietQrPayloadBuilder.Build("970436", "0011001234567", 1_500_000m, "AR1234567890AB")
            .ShouldBe("00020101021238570010A00000072701270006970436011300110012345670208QRIBFTTA5303704540715000005802VN62180814AR1234567890AB6304E1FD");
    }

    [Fact]
    public void Build_Should_Round_Amount_To_Whole_Vnd()
    {
        var qr = VietQrPayloadBuilder.Build("970415", "123456789", 1000.6m, "AR1");
        ParseTlv(qr).Single(x => x.Id == "54").Value.ShouldBe("1001");
    }

    [Theory]
    [InlineData("Trả tiền chuối đợt 1", "Tra tien chuoi dot 1")]
    [InlineData("Đặng Thị Ánh", "Dang Thi Anh")]
    [InlineData("a-b_c", "a b c")]
    public void NormalizeContent_Should_Remove_Diacritics(string input, string expected)
    {
        VietQrPayloadBuilder.NormalizeContent(input).ShouldBe(expected);
    }

    [Fact]
    public void NormalizeContent_Should_Cut_To_25_Chars()
    {
        VietQrPayloadBuilder.NormalizeContent(new string('A', 40)).Length.ShouldBe(25);
    }

    [Theory]
    [InlineData("000000", "123456789", 1000, "AR1")]
    [InlineData("970436", "12AB56", 1000, "AR1")]
    [InlineData("970436", "123", 1000, "AR1")]
    [InlineData("970436", "123456789", 0, "AR1")]
    [InlineData("970436", "123456789", 1000, "")]
    [InlineData("970436", "123456789", 1000, "---")]
    [InlineData("970436", "123456789", -5, "AR1")]
    [InlineData("999999", "123456789", 1000, "AR1")]
    public void Build_With_Invalid_Input_Should_Throw(string bin, string account, int amount, string content)
    {
        var ex = Should.Throw<BusinessException>(() => VietQrPayloadBuilder.Build(bin, account, amount, content));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.VietQrInvalidInput);
    }

    [Theory]
    [InlineData("970436")]
    [InlineData("970415")]
    [InlineData("970418")]
    [InlineData("970405")]
    [InlineData("970407")]
    [InlineData("970422")]
    [InlineData("970416")]
    [InlineData("970432")]
    [InlineData("970403")]
    [InlineData("970423")]
    public void Catalog_Should_Contain_Required_Banks(string bin)
    {
        VietQrBankCatalog.IsKnown(bin).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, "Không đồng")]
    [InlineData(1_005_000, "Một triệu không trăm linh năm nghìn đồng")]
    [InlineData(21_000_000, "Hai mươi mốt triệu đồng")]
    [InlineData(1_000_000_000, "Một tỷ đồng")]
    [InlineData(1_000_005, "Một triệu không trăm linh năm đồng")]
    [InlineData(1_000_000_005, "Một tỷ không trăm linh năm đồng")]
    public void AmountInWords_Should_Read_Vietnamese(long amount, string expected)
    {
        VndAmountInWords.Read(amount).ShouldBe(expected);
    }

    private static List<(string Id, string Value)> ParseTlv(string data)
    {
        var list = new List<(string, string)>();
        var i = 0;
        while (i < data.Length)
        {
            var id = data.Substring(i, 2);
            var len = int.Parse(data.Substring(i + 2, 2));
            list.Add((id, data.Substring(i + 4, len)));
            i += 4 + len;
        }
        i.ShouldBe(data.Length);
        return list;
    }
}
