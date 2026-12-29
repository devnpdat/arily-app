using System;
using Arily.Collection;
using Arily.Enums;
using Arily.Finance;
using Arily.Sales;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Finance;

public class MoneyGuardTests
{
    [Fact]
    public void PurchaseAdvance_Negative_Amount_Should_Throw()
    {
        var ex = Should.Throw<BusinessException>(() => NewAdvance(-1));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseAdvanceAmountMustNotBeNegative);
    }

    [Fact]
    public void PurchaseAdvance_Amount_Should_Be_Rounded_Away_From_Zero()
    {
        NewAdvance(1000.5m).Amount.ShouldBe(1001m);
        NewAdvance(1000.4m).Amount.ShouldBe(1000m);
    }

    [Fact]
    public void PurchaseAdvance_SetAmount_Negative_Should_Throw_And_Keep_Old_Value()
    {
        var advance = NewAdvance(500);
        Should.Throw<BusinessException>(() => advance.SetAmount(-5))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseAdvanceAmountMustNotBeNegative);
        advance.Amount.ShouldBe(500m);
    }

    [Fact]
    public void LossAdjustment_Negative_Amount_Should_Throw()
    {
        var ex = Should.Throw<BusinessException>(() => NewLoss(-0.01m));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.LossAdjustmentAmountMustNotBeNegative);
    }

    [Fact]
    public void LossAdjustment_Amount_Should_Be_Rounded()
    {
        NewLoss(2500.5m).LossAmount.ShouldBe(2501m);
    }

    [Fact]
    public void PurchaseOrderDetail_Amount_Should_Be_Rounded()
    {
        // 12,345 x 7.777 = 96.007,065
        new PurchaseOrderDetail(Guid.NewGuid(), Guid.NewGuid(), 12.345m, 7_777m).Amount.ShouldBe(96_007m);
        // 0,5 x 12.345 = 6.172,5 -> 6.173
        new PurchaseOrderDetail(Guid.NewGuid(), Guid.NewGuid(), 0.5m, 12_345m).Amount.ShouldBe(6_173m);
    }

    [Fact]
    public void SalesOrder_Amounts_Should_Be_Rounded_And_Consistent()
    {
        var order = new SalesOrder(Guid.NewGuid(), null, "SO-1", Guid.NewGuid(), DateTime.UtcNow);
        order.SetAmounts(1000.5m, 0.4m);

        order.TotalAmount.ShouldBe(1001m);
        order.DiscountAmount.ShouldBe(0m);
        order.NetAmount.ShouldBe(1001m);
        order.DebtAmount.ShouldBe(1001m);

        order.SetPaidAmount(400.5m);
        order.PaidAmount.ShouldBe(401m);
        order.DebtAmount.ShouldBe(600m);
    }

    [Fact]
    public void CustomerDebtLedger_Amount_Should_Be_Rounded()
    {
        var row = new CustomerDebtLedger(Guid.NewGuid(), null, Guid.NewGuid(), default, 99.5m, 199.4m, DateTime.UtcNow);
        row.Amount.ShouldBe(100m);
        row.RunningBalance.ShouldBe(199m);
    }

    [Fact]
    public void WeighingTicket_SetWeights_Should_Apply_Same_Guard_And_Recompute_Net()
    {
        var ticket = new WeighingTicket(Guid.NewGuid(), null, Guid.NewGuid(), "WT-1", 100, 5, DateTime.UtcNow);

        ticket.SetWeights(80, 10);
        ticket.NetWeightKg.ShouldBe(70m);

        Should.Throw<BusinessException>(() => ticket.SetWeights(10, 10))
            .Code.ShouldBe(ArilyDomainErrorCodes.WeighingTareMustBeLessThanGross);
        Should.Throw<BusinessException>(() => ticket.SetWeights(0, 0))
            .Code.ShouldBe(ArilyDomainErrorCodes.WeighingGrossMustBePositive);
        Should.Throw<BusinessException>(() => ticket.SetWeights(10, -1))
            .Code.ShouldBe(ArilyDomainErrorCodes.WeighingTareMustNotBeNegative);

        // Lỗi guard không làm đổi giá trị cũ.
        ticket.GrossWeightKg.ShouldBe(80m);
        ticket.NetWeightKg.ShouldBe(70m);
    }

    private static PurchaseAdvance NewAdvance(decimal amount) =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), amount, PaymentMethod.Cash, DateTime.UtcNow);

    private static LossAdjustmentOrder NewLoss(decimal amount) =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "LA-1", 1m, amount);
}
