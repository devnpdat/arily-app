using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.CollectionSessions;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class CollectionSessionTotalsTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ICollectionSessionAppService _service;
    private readonly IRepository<CollectionSession, Guid> _sessions;
    private readonly IRepository<PurchaseOrder, Guid> _orders;
    private readonly ICurrentTenant _currentTenant;

    public CollectionSessionTotalsTests()
    {
        _service = GetRequiredService<ICollectionSessionAppService>();
        _sessions = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private async Task<Guid> SeedSessionAsync(Guid tenantId, string code)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => _sessions.InsertAsync(
            new CollectionSession(id, tenantId, code, "Phien " + code, DateTime.UtcNow, Guid.NewGuid()),
            autoSave: true));
        return id;
    }

    private async Task SeedOrderAsync(Guid tenantId, Guid sessionId, string no, decimal kg, decimal amount, bool cancel = false)
    {
        await WithUnitOfWorkAsync(() =>
        {
            var p = new PurchaseOrder(Guid.NewGuid(), tenantId, sessionId, Guid.NewGuid(), Guid.NewGuid(), no, DateTime.UtcNow)
            {
                ExpectedQuantityKg = kg,
                UnitPrice = 10_000m,
                GrossAmount = amount
            };
            if (cancel) p.Cancel("Huy de test");
            return _orders.InsertAsync(p, autoSave: true);
        });
    }

    [Fact]
    public async Task Totals_Should_Skip_Cancelled_Orders()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var s = await SeedSessionAsync(tenant, "S1");
            await SeedOrderAsync(tenant, s, "A1", 100m, 1_000_000m);
            await SeedOrderAsync(tenant, s, "A2", 50.5m, 505_000m);
            await SeedOrderAsync(tenant, s, "A3", 999m, 9_990_000m, cancel: true);

            var dto = await WithUnitOfWorkAsync(() => _service.GetAsync(s));

            dto.OrderCount.ShouldBe(2);
            dto.TotalQuantityKg.ShouldBe(150.5m);
            dto.TotalAmount.ShouldBe(1_505_000m);
        }
    }

    [Fact]
    public async Task Totals_Should_Be_Zero_When_Session_Has_No_Orders()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var s = await SeedSessionAsync(tenant, "S2");

            var dto = await WithUnitOfWorkAsync(() => _service.GetAsync(s));

            dto.OrderCount.ShouldBe(0);
            dto.TotalQuantityKg.ShouldBe(0m);
            dto.TotalAmount.ShouldBe(0m);
        }
    }

    [Fact]
    public async Task List_Should_Fill_Totals_Per_Session()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var s1 = await SeedSessionAsync(tenant, "L1");
            var s2 = await SeedSessionAsync(tenant, "L2");
            var s3 = await SeedSessionAsync(tenant, "L3");
            await SeedOrderAsync(tenant, s1, "B1", 10m, 100_000m);
            await SeedOrderAsync(tenant, s1, "B2", 5m, 50_000m, cancel: true);
            await SeedOrderAsync(tenant, s2, "B3", 20m, 200_000m);
            await SeedOrderAsync(tenant, s2, "B4", 30m, 300_000m);

            var list = await WithUnitOfWorkAsync(() =>
                _service.GetListAsync(new GetCollectionSessionListInput { MaxResultCount = 50 }));

            var d1 = list.Items.Single(x => x.Id == s1);
            d1.OrderCount.ShouldBe(1);
            d1.TotalQuantityKg.ShouldBe(10m);
            d1.TotalAmount.ShouldBe(100_000m);

            var d2 = list.Items.Single(x => x.Id == s2);
            d2.OrderCount.ShouldBe(2);
            d2.TotalQuantityKg.ShouldBe(50m);
            d2.TotalAmount.ShouldBe(500_000m);

            var d3 = list.Items.Single(x => x.Id == s3);
            d3.OrderCount.ShouldBe(0);
            d3.TotalQuantityKg.ShouldBe(0m);
            d3.TotalAmount.ShouldBe(0m);
        }
    }
}
