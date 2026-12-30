using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Finance.FarmerDebtLedgers;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerDebtBalanceTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IFarmerDebtLedgerAppService _appService;
    private readonly FarmerDebtLedgerManager _ledgerManager;
    private readonly IRepository<Farmer, Guid> _farmerRepository;

    public FarmerDebtBalanceTests()
    {
        _appService = GetRequiredService<IFarmerDebtLedgerAppService>();
        _ledgerManager = GetRequiredService<FarmerDebtLedgerManager>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
    }

    private async Task<Guid> NewFarmerAsync(string code, string name, string phone)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, code, name, phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    // Mỗi dòng ghi trong UoW riêng và cách nhau vài ms để CreationTime tăng dần (thứ tự "mới nhất" theo CreationTime).
    private async Task PostAsync(Guid farmerId, FarmerDebtLedgerType type, decimal amount, string reference, DateTime date)
    {
        await WithUnitOfWorkAsync(() => _ledgerManager.PostAsync(farmerId, type, amount, null, reference, date));
        await Task.Delay(15);
    }

    /// <summary>A: 5tr + 2tr - 1tr = 6tr · B: 3tr - 500k = 2,5tr · C: 1tr - 1tr = 0.</summary>
    private async Task<(Guid A, Guid B, Guid C)> SeedAsync(string tag)
    {
        var a = await NewFarmerAsync($"BAL{tag}-A", "Bal An " + tag, "0911000001");
        var b = await NewFarmerAsync($"BAL{tag}-B", "Bal Binh " + tag, "0911000002");
        var c = await NewFarmerAsync($"BAL{tag}-C", "Bal Chi " + tag, "0911000003");

        await PostAsync(a, FarmerDebtLedgerType.Purchase, 5_000_000, "T-A1", new DateTime(2026, 12, 1));
        await PostAsync(b, FarmerDebtLedgerType.Purchase, 3_000_000, "T-B1", new DateTime(2026, 12, 2));
        await PostAsync(c, FarmerDebtLedgerType.Purchase, 1_000_000, "T-C1", new DateTime(2026, 12, 3));
        await PostAsync(a, FarmerDebtLedgerType.Purchase, 2_000_000, "T-A2", new DateTime(2026, 12, 4));
        await PostAsync(b, FarmerDebtLedgerType.Advance, 500_000, "T-B2", new DateTime(2026, 12, 5));
        await PostAsync(c, FarmerDebtLedgerType.Payment, 1_000_000, "T-C2", new DateTime(2026, 12, 6));
        await PostAsync(a, FarmerDebtLedgerType.Payment, 1_000_000, "T-A3", new DateTime(2026, 12, 7));
        return (a, b, c);
    }

    private static GetFarmerDebtBalanceListInput Input(string tag, bool onlyOutstanding = true, string? filter = null) => new()
    {
        Filter = filter ?? $"BAL{tag}-",
        OnlyOutstanding = onlyOutstanding,
        MaxResultCount = 100
    };

    [Fact]
    public async Task Balance_Should_Be_Latest_Ledger_Row_And_Sorted_Desc()
    {
        var (a, b, _) = await SeedAsync("1");

        var result = await WithUnitOfWorkAsync(() => _appService.GetBalancesAsync(Input("1")));

        result.Items.Select(x => x.FarmerId).ToList().ShouldBe(new[] { a, b });
        result.Items[0].Balance.ShouldBe(6_000_000);
        result.Items[0].FarmerName.ShouldBe("Bal An 1");
        result.Items[0].FarmerCode.ShouldBe("BAL1-A");
        result.Items[0].LastTransactionDate.ShouldBe(new DateTime(2026, 12, 7));
        result.Items[1].Balance.ShouldBe(2_500_000);
        result.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task OnlyOutstanding_Should_Exclude_Zero_Balance_And_False_Includes_It()
    {
        var (_, _, c) = await SeedAsync("2");

        var outstanding = await WithUnitOfWorkAsync(() => _appService.GetBalancesAsync(Input("2")));
        outstanding.Items.ShouldNotContain(x => x.FarmerId == c);

        var all = await WithUnitOfWorkAsync(() => _appService.GetBalancesAsync(Input("2", onlyOutstanding: false)));
        all.TotalCount.ShouldBe(3);
        all.Items.Single(x => x.FarmerId == c).Balance.ShouldBe(0);
        all.Items.Last().FarmerId.ShouldBe(c);
    }

    [Fact]
    public async Task TotalOutstanding_Should_Cover_All_Matching_Rows_Not_Only_Current_Page()
    {
        await SeedAsync("3");

        var input = Input("3");
        input.MaxResultCount = 1;
        var result = await WithUnitOfWorkAsync(() => _appService.GetBalancesAsync(input));

        result.Items.Count.ShouldBe(1);
        result.TotalCount.ShouldBe(2);
        result.TotalOutstanding.ShouldBe(8_500_000);
    }

    [Fact]
    public async Task Filter_Should_Match_By_Name()
    {
        var (a, _, _) = await SeedAsync("4");

        var result = await WithUnitOfWorkAsync(() => _appService.GetBalancesAsync(Input("4", filter: "Bal An 4")));

        result.Items.Single().FarmerId.ShouldBe(a);
        result.TotalOutstanding.ShouldBe(6_000_000);
    }
}
