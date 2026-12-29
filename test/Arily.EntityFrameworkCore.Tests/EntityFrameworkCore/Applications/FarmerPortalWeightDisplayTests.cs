using System;
using Arily.Enums;
using Arily.FarmerLinks;
using Shouldly;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerPortalWeightDisplayTests
{
    private static FarmerTicketModel Model(WeightUnit? unit) => new()
    {
        TicketId = Guid.NewGuid(),
        TicketNo = "PC-0001",
        Date = new DateTime(2026, 12, 29),
        ProductName = "Sầu riêng",
        GrossWeightKg = 1300m,
        TareWeightKg = 50m,
        NetWeightKg = 1250m,
        PayableWeightKg = 1250m,
        UnitPriceVnd = 10000m,
        TotalAmountVnd = 12500000m,
        InputUnit = unit
    };

    [Fact]
    public void Ticket_Input_In_Ta_Shows_Ta_With_Kg()
    {
        var html = FarmerPortalHtmlRenderer.RenderTicket(Model(WeightUnit.Ta), "secret");

        html.ShouldContain("12,5 tạ (1.250 kg)");
        html.ShouldContain("13 tạ (1.300 kg)");
        html.ShouldContain("0,5 tạ (50 kg)");
    }

    [Theory]
    [InlineData(WeightUnit.Kg)]
    [InlineData(null)]
    public void Ticket_Input_In_Kg_Or_Missing_Shows_Kg_With_Thousand_Separator(WeightUnit? unit)
    {
        var html = FarmerPortalHtmlRenderer.RenderTicket(Model(unit), "secret");

        html.ShouldContain("1.250 kg");
        html.ShouldContain("1.300 kg");
        html.ShouldNotContain("tạ");
    }
}
