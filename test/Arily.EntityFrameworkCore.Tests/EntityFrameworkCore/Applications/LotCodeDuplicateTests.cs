using System;
using System.Threading.Tasks;
using Arily.Inventory;
using Arily.Inventory.Lots;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class LotCodeDuplicateTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ILotAppService _service;

    public LotCodeDuplicateTests()
    {
        _service = GetRequiredService<ILotAppService>();
    }

    private static CreateLotDto NewInput(string code) => new()
    {
        LotCode = code,
        PurchaseOrderId = Guid.NewGuid(),
        FarmerId = Guid.NewGuid(),
        ProductId = Guid.NewGuid(),
        WarehouseId = Guid.NewGuid(),
        ReceivedQuantityKg = 10m,
        ReceivedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task Create_With_Live_Duplicate_Code_Should_Throw_BusinessException()
    {
        await WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-1")));

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-1"))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.InventoryLotCodeDuplicate);
    }

    [Fact]
    public async Task Create_With_Code_Of_Soft_Deleted_Lot_Should_Throw_BusinessException()
    {
        var first = await WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-2")));
        await WithUnitOfWorkAsync(() => _service.DeleteAsync(first.Id));

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(() => _service.CreateAsync(NewInput("LOT-DUP-2"))));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.InventoryLotCodeDuplicate);
    }
}
