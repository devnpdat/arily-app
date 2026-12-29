using System;
using System.Linq;
using Arily.Crm;
using Arily.Sales;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Sales;

public class SalesOrderDetailTests
{
    private static SalesOrder NewOrder() =>
        new(Guid.NewGuid(), null, "SO-1", Guid.NewGuid(), DateTime.UtcNow);

    private static SalesOrderDetail Line(decimal qty, decimal price, decimal? vat, Guid? lotId = null) =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), lotId, qty, price, vat);

    [Fact]
    public void Detail_Should_Compute_LineAmount_And_VatAmount_Rounded()
    {
        // 12,345 x 7.777 = 96.007,065 -> 96.007; VAT 8% = 7.680,56 -> 7.681
        var d = Line(12.345m, 7_777m, 8m);
        d.LineAmount.ShouldBe(96_007m);
        d.VatAmount.ShouldBe(7_681m);
    }

    [Fact]
    public void Recalculate_Should_Sum_Multiple_Lines_With_Different_Vat()
    {
        var order = NewOrder();
        var lines = new[]
        {
            Line(10m, 20_000m, 0m),     // 200.000, VAT 0
            Line(5m, 15_000m, 5m),      //  75.000, VAT 3.750
            Line(2.5m, 33_333m, 8m),    //  83.333 (83.332,5 -> 83.333), VAT 6.666,64 -> 6.667
            Line(1m, 10_001m, 10m)      //  10.001, VAT 1.000,1 -> 1.000
        };

        order.RecalculateFromDetails(lines, 0m);

        order.TotalAmount.ShouldBe(368_334m);
        order.VatAmount.ShouldBe(11_417m);
        order.DiscountAmount.ShouldBe(0m);
        order.NetAmount.ShouldBe(368_334m + 11_417m);
        order.DebtAmount.ShouldBe(order.NetAmount);
        order.Details.Count.ShouldBe(4);
    }

    [Fact]
    public void Recalculate_Should_Replace_Previous_Lines_And_Keep_Paid_Amount()
    {
        var order = NewOrder();
        order.RecalculateFromDetails(new[] { Line(1m, 1_000m, 0m) }, 0m);
        order.SetPaidAmount(400m);

        order.RecalculateFromDetails(new[] { Line(2m, 5_000m, 10m) }, 0m);

        order.Details.Count.ShouldBe(1);
        order.TotalAmount.ShouldBe(10_000m);
        order.VatAmount.ShouldBe(1_000m);
        order.NetAmount.ShouldBe(11_000m);
        order.DebtAmount.ShouldBe(10_600m);
    }

    [Fact]
    public void Discount_Greater_Than_Total_Should_Throw_And_Keep_State()
    {
        var order = NewOrder();
        order.RecalculateFromDetails(new[] { Line(1m, 1_000m, 0m) }, 100m);

        Should.Throw<BusinessException>(() =>
                order.RecalculateFromDetails(new[] { Line(1m, 500m, 0m) }, 501m))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderDiscountInvalid);

        order.TotalAmount.ShouldBe(1_000m);
        order.DiscountAmount.ShouldBe(100m);
        order.Details.Count.ShouldBe(1);
    }

    [Fact]
    public void Discount_Equal_To_Total_Should_Be_Allowed()
    {
        var order = NewOrder();
        order.RecalculateFromDetails(new[] { Line(1m, 500m, 0m) }, 500m);
        order.NetAmount.ShouldBe(0m);
    }

    [Fact]
    public void Negative_Discount_Should_Throw()
    {
        var order = NewOrder();
        Should.Throw<BusinessException>(() =>
                order.RecalculateFromDetails(new[] { Line(1m, 500m, 0m) }, -1m))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderDiscountInvalid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(10)]
    public void Valid_VatRate_Should_Be_Accepted(int rate)
    {
        Line(1m, 1_000m, rate).VatRate.ShouldBe((decimal)rate);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(15)]
    [InlineData(100)]
    public void Invalid_VatRate_Should_Throw(int rate)
    {
        Should.Throw<BusinessException>(() => Line(1m, 1_000m, rate))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderVatRateInvalid);
    }

    [Fact]
    public void Invalid_Quantity_Or_UnitPrice_Should_Throw()
    {
        Should.Throw<BusinessException>(() => Line(0m, 1_000m, 0m))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderDetailQuantityInvalid);
        Should.Throw<BusinessException>(() => Line(-1m, 1_000m, 0m))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderDetailQuantityInvalid);
        Should.Throw<BusinessException>(() => Line(1m, -1m, 0m))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderDetailUnitPriceInvalid);
        Line(1m, 0m, 0m).LineAmount.ShouldBe(0m);
    }

    [Fact]
    public void Discount_Should_Be_Allocated_Pro_Rata_And_Vat_Computed_After_Discount()
    {
        var order = NewOrder();
        var l1 = Line(1m, 100_000m, 5m);
        var l2 = Line(1m, 50_000m, 10m);

        order.RecalculateFromDetails(new[] { l1, l2 }, 10_001m);

        // 10.001 x 100/150 = 6.667,33 -> 6.667; 10.001 x 50/150 = 3.333,67 -> 3.334
        l1.DiscountAllocated.ShouldBe(6_667m);
        l2.DiscountAllocated.ShouldBe(3_334m);
        (l1.DiscountAllocated + l2.DiscountAllocated).ShouldBe(10_001m);
        // VAT trên phần sau chiết khấu: 93.333 x 5% = 4.666,65 -> 4.667; 46.666 x 10% = 4.666,6 -> 4.667
        l1.VatAmount.ShouldBe(4_667m);
        l2.VatAmount.ShouldBe(4_667m);
        order.VatAmount.ShouldBe(9_334m);
        order.NetAmount.ShouldBe(150_000m - 10_001m + 9_334m);
    }

    [Fact]
    public void Discount_Rounding_Remainder_Goes_To_Largest_Line_And_Sum_Is_Exact()
    {
        var order = NewOrder();
        var lines = new[]
        {
            Line(1m, 10_000m, 0m),
            Line(1m, 10_000m, 0m),
            Line(1m, 10_000m, 0m)
        };

        order.RecalculateFromDetails(lines, 100m);

        // 33,33 -> 33 mỗi dòng (tổng 99), dư 1 dồn vào dòng lớn nhất (hoà thì dòng đầu)
        lines.Sum(x => x.DiscountAllocated).ShouldBe(100m);
        lines[0].DiscountAllocated.ShouldBe(34m);
        lines[1].DiscountAllocated.ShouldBe(33m);
        lines[2].DiscountAllocated.ShouldBe(33m);
    }

    [Fact]
    public void Discount_Negative_Remainder_Is_Taken_From_Largest_Line()
    {
        var order = NewOrder();
        var lines = new[]
        {
            Line(1m, 3_000m, 0m),
            Line(1m, 3_000m, 0m),
            Line(1m, 3_001m, 0m)
        };

        // 2 x round(2/9001*3000=0,6666)... tổng làm tròn có thể lệch; tổng phân bổ vẫn phải đúng 2
        order.RecalculateFromDetails(lines, 2m);

        lines.Sum(x => x.DiscountAllocated).ShouldBe(2m);
        lines.ShouldAllBe(x => x.DiscountAllocated >= 0m && x.DiscountAllocated <= x.LineAmount);
    }

    [Fact]
    public void Discount_Equal_To_Total_Should_Give_Zero_Vat()
    {
        var order = NewOrder();
        var l1 = Line(1m, 100_000m, 10m);
        var l2 = Line(1m, 50_000m, 5m);

        order.RecalculateFromDetails(new[] { l1, l2 }, 150_000m);

        l1.VatAmount.ShouldBe(0m);
        l2.VatAmount.ShouldBe(0m);
        order.VatAmount.ShouldBe(0m);
        order.NetAmount.ShouldBe(0m);
    }

    [Fact]
    public void Null_VatRate_Means_Not_Taxable_And_Differs_From_Zero_Percent()
    {
        var kct = Line(1m, 1_000m, null);
        kct.VatRate.ShouldBeNull();
        kct.VatAmount.ShouldBe(0m);

        var zero = Line(1m, 1_000m, 0m);
        zero.VatRate.ShouldBe(0m);
        zero.VatAmount.ShouldBe(0m);

        var order = NewOrder();
        order.RecalculateFromDetails(new[] { kct }, 100m);
        order.VatAmount.ShouldBe(0m);
        order.NetAmount.ShouldBe(900m);
        kct.VatRate.ShouldBeNull();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-0.6)]
    [InlineData(1_001)]
    public void SetPaidAmount_Out_Of_Range_Should_Throw_And_Keep_State(double paid)
    {
        var order = NewOrder();
        order.RecalculateFromDetails(new[] { Line(1m, 1_000m, 0m) }, 0m);
        order.SetPaidAmount(300m);

        Should.Throw<BusinessException>(() => order.SetPaidAmount((decimal)paid))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderPaidAmountInvalid);

        order.PaidAmount.ShouldBe(300m);
        order.DebtAmount.ShouldBe(700m);
    }

    [Fact]
    public void SetPaidAmount_Zero_And_Full_Net_Should_Be_Valid()
    {
        var order = NewOrder();
        order.RecalculateFromDetails(new[] { Line(1m, 1_000m, 0m) }, 0m);

        order.SetPaidAmount(0m);
        order.DebtAmount.ShouldBe(1_000m);

        order.SetPaidAmount(1_000m);
        order.DebtAmount.ShouldBe(0m);
    }

    [Fact]
    public void Net_Below_Paid_Should_Throw_And_Keep_State()
    {
        var order = NewOrder();
        order.RecalculateFromDetails(new[] { Line(1m, 1_000m, 0m) }, 0m);
        order.SetPaidAmount(800m);

        Should.Throw<BusinessException>(() =>
                order.RecalculateFromDetails(new[] { Line(1m, 1_500m, 0m) }, 800m))
            .Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderNetBelowPaid);

        order.TotalAmount.ShouldBe(1_000m);
        order.NetAmount.ShouldBe(1_000m);
        order.DebtAmount.ShouldBe(200m);
        order.Details.Count.ShouldBe(1);

        // Net == Paid vẫn hợp lệ (nợ = 0)
        order.RecalculateFromDetails(new[] { Line(1m, 800m, 0m) }, 0m);
        order.DebtAmount.ShouldBe(0m);
    }

    [Fact]
    public void PaymentMethod_Default_Should_Be_Cash()
    {
        NewOrder().PaymentMethod.ShouldBe(Arily.Enums.SalesPaymentMethod.Cash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0123456789")]
    [InlineData("0123456789-001")]
    public void Valid_TaxCode_Should_Be_Accepted(string? taxCode)
    {
        var c = new Customer(Guid.NewGuid(), null, "KH", "Công ty A");
        c.SetTaxCode(taxCode);
        c.TaxCode.ShouldBe(string.IsNullOrWhiteSpace(taxCode) ? null : taxCode);
    }

    [Theory]
    [InlineData("123456789")]          // 9 chữ số
    [InlineData("01234567890")]        // 11 chữ số
    [InlineData("0123456789-12")]      // hậu tố 2 chữ số
    [InlineData("0123456789-1234")]    // hậu tố 4 chữ số
    [InlineData("0123456789001")]      // thiếu dấu "-"
    [InlineData("012345678a")]         // có chữ
    [InlineData("0123456789-abc")]
    [InlineData("0123456789 -001")]
    [InlineData("0123456789\n-001")]
    public void Invalid_TaxCode_Should_Throw_And_Keep_Old_Value(string taxCode)
    {
        var c = new Customer(Guid.NewGuid(), null, "KH", "Công ty A");
        c.SetTaxCode("0123456789");

        Should.Throw<BusinessException>(() => c.SetTaxCode(taxCode))
            .Code.ShouldBe(ArilyDomainErrorCodes.CustomerTaxCodeInvalid);
        c.TaxCode.ShouldBe("0123456789");
    }
}
