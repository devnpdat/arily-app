using System;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Inventory;

public class LotIssueTests
{
    private static Lot NewLot(decimal kg) =>
        new(Guid.NewGuid(), null, "LOT-T", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), kg, DateTime.UtcNow);

    private static void AssertInsufficient(Action act) =>
        Should.Throw<BusinessException>(act).Code.ShouldBe(ArilyDomainErrorCodes.InventoryInsufficientStock);

    [Fact]
    public void New_Lot_Has_Current_Equal_Received()
    {
        var lot = NewLot(1000m);
        lot.CurrentQuantityKg.ShouldBe(1000m);
        lot.Status.ShouldBe(LotStatus.InStock);
    }

    [Fact]
    public void Issue_400_Of_1000_Leaves_600_PartialSold()
    {
        var lot = NewLot(1000m);
        lot.Issue(400m);
        lot.CurrentQuantityKg.ShouldBe(600m);
        lot.Status.ShouldBe(LotStatus.PartialSold);
    }

    [Fact]
    public void Issue_700_After_400_Is_InsufficientStock_And_Does_Not_Change_Lot()
    {
        var lot = NewLot(1000m);
        lot.Issue(400m);
        AssertInsufficient(() => lot.Issue(700m));
        lot.CurrentQuantityKg.ShouldBe(600m);
        lot.Status.ShouldBe(LotStatus.PartialSold);
    }

    [Fact]
    public void Issue_All_Makes_Lot_Sold_And_Never_Negative()
    {
        var lot = NewLot(1000m);
        lot.Issue(1000m);
        lot.CurrentQuantityKg.ShouldBe(0m);
        lot.Status.ShouldBe(LotStatus.Sold);
        AssertInsufficient(() => lot.Issue(0.001m));
        lot.CurrentQuantityKg.ShouldBe(0m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Issue_Non_Positive_Is_Invalid(int kg)
    {
        Should.Throw<BusinessException>(() => NewLot(10m).Issue(kg))
            .Code.ShouldBe(ArilyDomainErrorCodes.InventoryQuantityInvalid);
    }

    [Fact]
    public void Issue_More_Than_3_Decimals_Is_Rejected()
    {
        Should.Throw<BusinessException>(() => NewLot(10m).Issue(1.2345m))
            .Code.ShouldBe(ArilyDomainErrorCodes.WeightTooPrecise);
    }

    [Fact]
    public void Issue_From_Damaged_Lot_Is_InsufficientStock()
    {
        var lot = NewLot(10m);
        lot.Status = LotStatus.Damaged;
        AssertInsufficient(() => lot.Issue(1m));
    }

    [Fact]
    public void SetSource_Records_PurchaseOrder_And_Garden()
    {
        var lot = NewLot(10m);
        var po = Guid.NewGuid();
        var garden = Guid.NewGuid();
        lot.SetSource(po, garden);
        lot.SourcePurchaseOrderId.ShouldBe(po);
        lot.GardenId.ShouldBe(garden);
    }
}
