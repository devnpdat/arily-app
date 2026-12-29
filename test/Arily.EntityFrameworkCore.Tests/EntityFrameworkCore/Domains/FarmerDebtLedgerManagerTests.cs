using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Finance;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class FarmerDebtLedgerManagerTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly FarmerDebtLedgerManager _manager;
    private readonly IRepository<FarmerDebtLedger, Guid> _repository;

    public FarmerDebtLedgerManagerTests()
    {
        _manager = GetRequiredService<FarmerDebtLedgerManager>();
        _repository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
    }

    [Fact]
    public async Task Same_Reference_Twice_Should_Create_One_Row()
    {
        var farmerId = Guid.NewGuid();
        var date = new DateTime(2026, 1, 1);

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Advance, 500_000, null, "ADV-1", date);
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Advance, 500_000, null, "ADV-1", date);
        });

        var rows = await WithUnitOfWorkAsync(async () =>
            (await _repository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).ToList());
        rows.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Purchase_Then_Advance_Should_Have_Correct_RunningBalance()
    {
        var farmerId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 1_000_000, null, "WT-1", new DateTime(2026, 1, 1));
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Advance, 300_000, null, "ADV-1", new DateTime(2026, 1, 2));
        });

        var rows = await WithUnitOfWorkAsync(async () =>
            (await _repository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.TransactionDate).ToList());
        rows[0].RunningBalance.ShouldBe(1_000_000);
        rows[1].Amount.ShouldBe(-300_000);
        rows[1].RunningBalance.ShouldBe(700_000);
    }

    [Fact]
    public async Task Backdated_Entry_Should_Use_Latest_Posted_Balance()
    {
        var farmerId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 1_000_000, null, "WT-10", new DateTime(2026, 1, 10));
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Advance, 300_000, null, "ADV-5", new DateTime(2026, 1, 5));
        });

        var rows = await WithUnitOfWorkAsync(async () =>
            (await _repository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime).ToList());
        rows[1].RunningBalance.ShouldBe(700_000);
    }

    [Fact]
    public async Task Reverse_Should_Zero_Balance_And_Be_Idempotent()
    {
        var farmerId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 1_000_000, null, "WT-R1", new DateTime(2026, 1, 1));
            await _manager.ReverseAsync(farmerId, FarmerDebtLedgerType.Purchase, "WT-R1", "test");
            await _manager.ReverseAsync(farmerId, FarmerDebtLedgerType.Purchase, "WT-R1", "test");
        });

        var rows = await WithUnitOfWorkAsync(async () =>
            (await _repository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime).ToList());
        rows.Count.ShouldBe(2);
        rows.Count(x => x.ReferenceNo == "REV-WT-R1").ShouldBe(1);
        rows.Last().RunningBalance.ShouldBe(0);
    }
}
