using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Enums;
using Arily.Inventory;
using Arily.Inventory.Lots;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class LotLabTestTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ILotLabTestAppService _service;
    private readonly ILotAppService _lotService;
    private readonly IRepository<Lot, Guid> _lots;
    private readonly ICurrentTenant _currentTenant;

    public LotLabTestTests()
    {
        _service = GetRequiredService<ILotLabTestAppService>();
        _lotService = GetRequiredService<ILotAppService>();
        _lots = GetRequiredService<IRepository<Lot, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private static DateOnly Today => VietnamDate.Today(DateTime.UtcNow);

    // requiresLab: true = mặc định của Product (cờ RequiresLabTestForChina = true), false = tắt cờ tường minh.
    private async Task<Guid> SeedLotAsync(string? market, bool requiresLab = true)
    {
        var id = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<Arily.Catalog.Product, Guid>>().InsertAsync(
                new Arily.Catalog.Product(productId, _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(),
                    "P-" + productId.ToString("N")[..12], requiresLab ? "Sau rieng" : "Mit")
                { RequiresLabTestForChina = requiresLab });            var lot = new Lot(id, _currentTenant.Id, "L-" + id.ToString("N")[..12], Guid.NewGuid(), Guid.NewGuid(),
                productId, Guid.NewGuid(), 100m, DateTime.UtcNow);
            lot.SetOrigin("VN-DT-01", "PHC-01", Today.AddDays(-5), market);
            await _lots.InsertAsync(lot);
        });
        return id;
    }

    private static CreateUpdateLotLabTestDto Input(LabAnalyte analyte = LabAnalyte.Cadmium, string reportNo = "R-1",
        decimal? value = null, decimal? limit = null, LabTestResult? result = null, DateOnly? sampled = null) =>
        new()
        {
            Analyte = analyte, LabName = "Lab A", ReportNo = reportNo, SampledDate = sampled ?? Today,
            ResultValue = value, LimitValue = limit, Result = result, Unit = "mg/kg"
        };

    private Task<LotLabTestDto> AddAsync(Guid lotId, CreateUpdateLotLabTestDto input) =>
        WithUnitOfWorkAsync(() => _service.CreateAsync(lotId, input));

    private async Task<string[]> WarningsAsync(Guid lotId) =>
        (await WithUnitOfWorkAsync(() => _lotService.GetAsync(lotId))).ComplianceWarnings;

    private static async Task ShouldFailWithAsync(Func<Task> action, string code) =>
        (await Should.ThrowAsync<BusinessException>(action)).Code.ShouldBe(code);

    [Fact]
    public async Task Result_Is_Computed_From_Value_And_Limit_Ignoring_Client_Result()
    {
        var lot = await SeedLotAsync("VN");
        // 0.5 <= 1.0 => Pass, dù client gửi Fail.
        (await AddAsync(lot, Input(value: 0.5m, limit: 1.0m, result: LabTestResult.Fail, reportNo: "A")))
            .Result.ShouldBe(LabTestResult.Pass);
        // Bằng ngưỡng vẫn đạt.
        (await AddAsync(lot, Input(value: 1.0m, limit: 1.0m, reportNo: "B"))).Result.ShouldBe(LabTestResult.Pass);
        // 2.0 > 1.0 => Fail, dù client gửi Pass.
        (await AddAsync(lot, Input(value: 2.0m, limit: 1.0m, result: LabTestResult.Pass, reportNo: "C")))
            .Result.ShouldBe(LabTestResult.Fail);
    }

    [Fact]
    public async Task Result_Is_Required_When_Value_Or_Limit_Missing()
    {
        var lot = await SeedLotAsync("VN");
        await ShouldFailWithAsync(() => AddAsync(lot, Input(value: 0.5m)), ArilyDomainErrorCodes.LotLabTestResultRequired);
        await ShouldFailWithAsync(() => AddAsync(lot, Input(limit: 1m)), ArilyDomainErrorCodes.LotLabTestResultRequired);
        await ShouldFailWithAsync(() => AddAsync(lot, Input()), ArilyDomainErrorCodes.LotLabTestResultRequired);
        (await AddAsync(lot, Input(result: LabTestResult.Pass))).Result.ShouldBe(LabTestResult.Pass);
    }

    [Fact]
    public async Task Negative_Values_Are_Rejected()
    {
        var lot = await SeedLotAsync("VN");
        await ShouldFailWithAsync(() => AddAsync(lot, Input(value: -0.1m, limit: 1m)), ArilyDomainErrorCodes.LotLabTestValueInvalid);
        await ShouldFailWithAsync(() => AddAsync(lot, Input(value: 0.1m, limit: -1m)), ArilyDomainErrorCodes.LotLabTestValueInvalid);
    }

    [Fact]
    public async Task Sampled_Date_In_Future_Is_Rejected_But_Today_Is_Allowed()
    {
        var lot = await SeedLotAsync("VN");
        await ShouldFailWithAsync(
            () => AddAsync(lot, Input(result: LabTestResult.Pass, sampled: Today.AddDays(1))),
            ArilyDomainErrorCodes.LotLabTestSampledDateInFuture);
        (await AddAsync(lot, Input(result: LabTestResult.Pass, sampled: Today))).SampledDate.ShouldBe(Today);
    }

    [Fact]
    public async Task Duplicate_Report_Is_Rejected_And_ReportNo_Is_Trimmed()
    {
        var lot = await SeedLotAsync("VN");
        var first = await AddAsync(lot, Input(result: LabTestResult.Pass, reportNo: "  R-9 "));
        first.ReportNo.ShouldBe("R-9");
        await ShouldFailWithAsync(() => AddAsync(lot, Input(result: LabTestResult.Pass, reportNo: "R-9")),
            ArilyDomainErrorCodes.LotLabTestDuplicate);
        // Chất khác cùng số phiếu thì được.
        await AddAsync(lot, Input(analyte: LabAnalyte.AuramineO, result: LabTestResult.Pass, reportNo: "R-9"));

        // Sửa thành trùng phiếu khác cũng bị chặn.
        var other = await AddAsync(lot, Input(result: LabTestResult.Pass, reportNo: "R-10"));
        await ShouldFailWithAsync(
            () => WithUnitOfWorkAsync(() => _service.UpdateAsync(other.Id, Input(result: LabTestResult.Pass, reportNo: "R-9"))),
            ArilyDomainErrorCodes.LotLabTestDuplicate);
    }

    [Fact]
    public async Task Warnings_For_Cn_Lot_Missing_Cadmium_And_AuramineO_Until_Pass()
    {
        var lot = await SeedLotAsync("CN");
        var w = await WarningsAsync(lot);
        w.ShouldContain(LotComplianceWarnings.MissingLabTestCadmium);
        w.ShouldContain(LotComplianceWarnings.MissingLabTestAuramineO);

        await AddAsync(lot, Input(LabAnalyte.Cadmium, value: 0.1m, limit: 0.5m));
        w = await WarningsAsync(lot);
        w.ShouldNotContain(LotComplianceWarnings.MissingLabTestCadmium);
        w.ShouldContain(LotComplianceWarnings.MissingLabTestAuramineO);

        await AddAsync(lot, Input(LabAnalyte.AuramineO, result: LabTestResult.Pass));
        (await WarningsAsync(lot)).ShouldNotContain(x => x.StartsWith("MissingLabTest"));
    }

    [Fact]
    public async Task Failed_Test_Warns_And_Does_Not_Count_As_Pass_For_Cn()
    {
        var lot = await SeedLotAsync("CN");
        var fail = await AddAsync(lot, Input(LabAnalyte.Cadmium, value: 2m, limit: 0.5m));
        var w = await WarningsAsync(lot);
        w.ShouldContain(LotComplianceWarnings.LabTestFailed);
        w.ShouldContain(LotComplianceWarnings.MissingLabTestCadmium);

        // Xoá phiếu Fail thì hết cảnh báo Fail.
        await WithUnitOfWorkAsync(() => _service.DeleteAsync(fail.Id));
        (await WarningsAsync(lot)).ShouldNotContain(LotComplianceWarnings.LabTestFailed);
    }

    [Fact]
    public async Task Cn_Lot_Of_Product_Without_Flag_Does_Not_Warn_Missing_But_Still_Warns_Failed()
    {
        var lot = await SeedLotAsync("CN", requiresLab: false);
        (await WarningsAsync(lot)).ShouldNotContain(x => x.StartsWith("MissingLabTest"));

        await AddAsync(lot, Input(LabAnalyte.Cadmium, value: 2m, limit: 0.5m));
        var w = await WarningsAsync(lot);
        w.ShouldContain(LotComplianceWarnings.LabTestFailed);
        w.ShouldNotContain(x => x.StartsWith("MissingLabTest"));
    }

    [Fact]
    public async Task Vn_Market_Lot_Does_Not_Warn_Missing_But_Still_Warns_Failed()
    {
        var lot = await SeedLotAsync("VN");
        (await WarningsAsync(lot)).ShouldNotContain(x => x.StartsWith("MissingLabTest"));

        await AddAsync(lot, Input(LabAnalyte.PesticideResidue, result: LabTestResult.Fail));
        var w = await WarningsAsync(lot);
        w.ShouldContain(LotComplianceWarnings.LabTestFailed);
        w.ShouldNotContain(x => x.StartsWith("MissingLabTest"));
    }

    [Fact]
    public async Task List_Page_Computes_Warnings_And_Summary_Per_Lot()
    {
        var cn = await SeedLotAsync("CN");
        var vn = await SeedLotAsync("VN");
        await AddAsync(cn, Input(LabAnalyte.Cadmium, result: LabTestResult.Fail, reportNo: "old", sampled: Today.AddDays(-10)));
        await AddAsync(cn, Input(LabAnalyte.Cadmium, result: LabTestResult.Pass, reportNo: "new", sampled: Today.AddDays(-1)));

        var page = await WithUnitOfWorkAsync(() => _lotService.GetListAsync(new GetLotListInput { MaxResultCount = 100 }));
        var cnDto = page.Items.Single(x => x.Id == cn);
        cnDto.ComplianceWarnings.ShouldContain(LotComplianceWarnings.LabTestFailed);
        cnDto.ComplianceWarnings.ShouldNotContain(LotComplianceWarnings.MissingLabTestCadmium);
        cnDto.LabTestSummary.Length.ShouldBe(1);
        cnDto.LabTestSummary[0].Result.ShouldBe(LabTestResult.Pass);
        page.Items.Single(x => x.Id == vn).LabTestSummary.ShouldBeEmpty();
    }

    [Fact]
    public async Task Other_Tenant_Does_Not_See_Or_Touch_Lab_Tests()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid lot, testId;
        using (_currentTenant.Change(tenantA))
        {
            lot = await SeedLotAsync("CN");
            testId = (await AddAsync(lot, Input(result: LabTestResult.Pass))).Id;
        }

        using (_currentTenant.Change(tenantB))
        {
            await ShouldFailWithAsync(() => WithUnitOfWorkAsync(() => _service.GetListAsync(lot)),
                ArilyDomainErrorCodes.InventoryLotNotFound);
            await ShouldFailWithAsync(() => AddAsync(lot, Input(result: LabTestResult.Pass, reportNo: "B-1")),
                ArilyDomainErrorCodes.InventoryLotNotFound);
            await ShouldFailWithAsync(() => WithUnitOfWorkAsync(() => _service.DeleteAsync(testId)),
                ArilyDomainErrorCodes.LotLabTestNotFound);
            await ShouldFailWithAsync(
                () => WithUnitOfWorkAsync(() => _service.UpdateAsync(testId, Input(result: LabTestResult.Fail))),
                ArilyDomainErrorCodes.LotLabTestNotFound);
        }

        using (_currentTenant.Change(tenantA))
            (await WithUnitOfWorkAsync(() => _service.GetListAsync(lot))).Items.ShouldContain(x => x.Id == testId);
    }
}
