using System;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Collection;

public class PurchaseOrderLifecycleTests
{
    private static PurchaseOrder NewOrder() =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "PO-LC", DateTime.UtcNow);

    private static PurchaseOrder InStatus(PurchaseOrderStatus status)
    {
        var o = NewOrder();
        switch (status)
        {
            case PurchaseOrderStatus.Confirmed: o.Confirm(); break;
            case PurchaseOrderStatus.Completed: o.Confirm(); o.Complete(); break;
            case PurchaseOrderStatus.Cancelled: o.Cancel("x"); break;
        }
        return o;
    }

    [Fact]
    public void New_Order_Is_Draft()
        => NewOrder().Status.ShouldBe(PurchaseOrderStatus.Draft);

    [Fact]
    public void Draft_Confirm_Complete_Is_Valid()
    {
        var o = NewOrder();
        o.Confirm();
        o.Status.ShouldBe(PurchaseOrderStatus.Confirmed);
        o.Complete();
        o.Status.ShouldBe(PurchaseOrderStatus.Completed);
    }

    [Theory]
    [InlineData(PurchaseOrderStatus.Draft)]
    [InlineData(PurchaseOrderStatus.Confirmed)]
    public void Cancel_From_Draft_Or_Confirmed_Stores_Reason_And_Time(PurchaseOrderStatus from)
    {
        var o = InStatus(from);
        o.Cancel("  Nong dan huy  ");
        o.Status.ShouldBe(PurchaseOrderStatus.Cancelled);
        o.CancelReason.ShouldBe("Nong dan huy");
        o.CancelledTime.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(PurchaseOrderStatus.Confirmed)]
    [InlineData(PurchaseOrderStatus.Completed)]
    [InlineData(PurchaseOrderStatus.Cancelled)]
    public void Confirm_From_Non_Draft_Throws(PurchaseOrderStatus from)
        => AssertInvalid(() => InStatus(from).Confirm());

    [Theory]
    [InlineData(PurchaseOrderStatus.Draft)]
    [InlineData(PurchaseOrderStatus.Completed)]
    [InlineData(PurchaseOrderStatus.Cancelled)]
    public void Complete_From_Non_Confirmed_Throws(PurchaseOrderStatus from)
        => AssertInvalid(() => InStatus(from).Complete());

    [Theory]
    [InlineData(PurchaseOrderStatus.Completed)]
    [InlineData(PurchaseOrderStatus.Cancelled)]
    public void Cancel_From_Completed_Or_Cancelled_Throws(PurchaseOrderStatus from)
        => AssertInvalid(() => InStatus(from).Cancel("x"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Cancel_Without_Reason_Throws_And_Keeps_Status(string? reason)
    {
        var o = NewOrder();
        var ex = Should.Throw<BusinessException>(() => o.Cancel(reason!));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderCancelReasonRequired);
        o.Status.ShouldBe(PurchaseOrderStatus.Draft);
        o.CancelReason.ShouldBeNull();
    }

    [Fact]
    public void Cancel_With_Reason_Over_500_Throws()
    {
        var ex = Should.Throw<BusinessException>(() => NewOrder().Cancel(new string('a', 501)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderCancelReasonTooLong);
    }

    private static void AssertInvalid(Action act)
    {
        var ex = Should.Throw<BusinessException>(act);
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderInvalidStatusTransition);
    }
}
