using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Finance.LossAdjustmentOrders;
using Arily.Inventory;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class LossReasonCodeTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ILossAdjustmentOrderAppService _service;
    private readonly ICurrentTenant _currentTenant;

    public LossReasonCodeTests()
    {
        _service = GetRequiredService<ILossAdjustmentOrderAppService>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private static CreateLossAdjustmentOrderDto Input(string? reason) => new()
    {
        LotId = Guid.NewGuid(),
        FarmerId = Guid.NewGuid(),
        PurchaseOrderId = Guid.NewGuid(),
        AdjustmentNo = "LA-" + Guid.NewGuid().ToString("N")[..8],
        LossQuantityKg = 5m,
        LossAmount = 50_000m,
        ReasonCode = reason
    };

    [Fact]
    public async Task Create_Should_Reject_Unknown_Reason_Code()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(() => _service.CreateAsync(Input("XYZ"))));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.LossAdjustmentReasonCodeInvalid);
        }
    }

    [Fact]
    public async Task Create_Should_Accept_Every_Valid_Reason_Code()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            foreach (var code in LossReasonCodes.All)
            {
                var dto = await WithUnitOfWorkAsync(() => _service.CreateAsync(Input(code)));
                dto.ReasonCode.ShouldBe(code);
            }
        }
    }

    [Fact]
    public async Task GetReasonCodes_Should_Return_Five_Codes_With_Display_Names()
    {
        var list = await _service.GetReasonCodesAsync();

        list.Select(x => x.Code).ShouldBe(new[] { "DRYING", "MOISTURE", "SPILL", "DAMAGED", "OTHER" });
        list.ShouldAllBe(x => !string.IsNullOrWhiteSpace(x.DisplayName));
    }

    [Fact]
    public void IsValid_Should_Be_Case_Sensitive_And_Null_Safe()
    {
        LossReasonCodes.IsValid("DRYING").ShouldBeTrue();
        LossReasonCodes.IsValid("drying").ShouldBeFalse();
        LossReasonCodes.IsValid(null).ShouldBeFalse();
    }
}
