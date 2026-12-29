using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Finance;
using Shouldly;
using Volo.Abp;
using Volo.Abp.DistributedLocking;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

public class FarmerDebtLockTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly FarmerDebtLedgerManager _manager;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly IUnitOfWorkManager _uowManager;
    private readonly ICurrentTenant _currentTenant;

    public FarmerDebtLockTests()
    {
        _manager = GetRequiredService<FarmerDebtLedgerManager>();
        _distributedLock = GetRequiredService<IAbpDistributedLock>();
        _uowManager = GetRequiredService<IUnitOfWorkManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private string LockName(Guid farmerId) => $"FarmerDebt:{_currentTenant.Id}:{farmerId}";

    [Fact]
    public async Task Lock_Should_Be_Held_Until_Uow_Is_Disposed()
    {
        var farmerId = Guid.NewGuid();

        using (var uow = _uowManager.Begin(requiresNew: true))
        {
            await _manager.AcquireFarmerLockAsync(farmerId);

            // UoW chưa complete/dispose: khoá vẫn bị giữ
            (await _distributedLock.TryAcquireAsync(LockName(farmerId), TimeSpan.Zero)).ShouldBeNull();

            await uow.CompleteAsync();

            // Đã complete nhưng chưa dispose: vẫn giữ
            (await _distributedLock.TryAcquireAsync(LockName(farmerId), TimeSpan.Zero)).ShouldBeNull();
        }

        await using var handle = await _distributedLock.TryAcquireAsync(LockName(farmerId), TimeSpan.Zero);
        handle.ShouldNotBeNull();
    }

    [Fact]
    public async Task Lock_Should_Be_Released_When_Uow_Is_Disposed_Without_Complete()
    {
        var farmerId = Guid.NewGuid();

        using (_uowManager.Begin(requiresNew: true))
        {
            await _manager.AcquireFarmerLockAsync(farmerId);
            (await _distributedLock.TryAcquireAsync(LockName(farmerId), TimeSpan.Zero)).ShouldBeNull();
        }

        await using var handle = await _distributedLock.TryAcquireAsync(LockName(farmerId), TimeSpan.Zero);
        handle.ShouldNotBeNull();
    }

    [Fact]
    public async Task Lock_Of_One_Farmer_Should_Not_Block_Another_Farmer()
    {
        var farmerA = Guid.NewGuid();
        var farmerB = Guid.NewGuid();

        using var uow = _uowManager.Begin(requiresNew: true);
        await _manager.AcquireFarmerLockAsync(farmerA);

        await using var handle = await _distributedLock.TryAcquireAsync(LockName(farmerB), TimeSpan.Zero);
        handle.ShouldNotBeNull();
    }

    [Fact]
    public async Task Post_Then_Reverse_In_One_Uow_Should_Be_Reentrant()
    {
        var farmerId = Guid.NewGuid();
        var sw = Stopwatch.StartNew();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 100_000, null, "WT-RE-1", new DateTime(2026, 1, 1));
            await _manager.ReverseAsync(farmerId, FarmerDebtLedgerType.Purchase, "WT-RE-1");
            await _manager.AcquireFarmerLockAsync(farmerId);
        });

        sw.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));

        // Sau khi UoW kết thúc, khoá đã được nhả
        await using var handle = await _distributedLock.TryAcquireAsync(LockName(farmerId), TimeSpan.Zero);
        handle.ShouldNotBeNull();
    }
}
