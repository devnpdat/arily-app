using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Inventory;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Guids;
using Volo.Abp.PermissionManagement;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class LotEditOriginPermissionSeedTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPermissionGrantRepository _grants;
    private readonly IGuidGenerator _guid;
    private readonly LotEditOriginPermissionDataSeedContributor _seed;

    public LotEditOriginPermissionSeedTests()
    {
        _grants = GetRequiredService<IPermissionGrantRepository>();
        _guid = GetRequiredService<IGuidGenerator>();
        _seed = GetRequiredService<LotEditOriginPermissionDataSeedContributor>();
    }

    [Fact]
    public async Task Seed_Grants_EditOrigin_To_Holders_Of_Create_Once_And_Is_Rerunnable()
    {
        var withCreate = "role-" + Guid.NewGuid().ToString("N");
        var withBoth = "role-" + Guid.NewGuid().ToString("N");
        var withoutCreate = "role-" + Guid.NewGuid().ToString("N");
        var userWithCreate = Guid.NewGuid().ToString();

        await WithUnitOfWorkAsync(async () =>
        {
            await _grants.InsertAsync(new PermissionGrant(_guid.Create(), LotEditOriginPermissionDataSeedContributor.CreatePermission, "R", withCreate), autoSave: true);
            await _grants.InsertAsync(new PermissionGrant(_guid.Create(), LotEditOriginPermissionDataSeedContributor.CreatePermission, "U", userWithCreate), autoSave: true);
            await _grants.InsertAsync(new PermissionGrant(_guid.Create(), LotEditOriginPermissionDataSeedContributor.CreatePermission, "R", withBoth), autoSave: true);
            await _grants.InsertAsync(new PermissionGrant(_guid.Create(), LotEditOriginPermissionDataSeedContributor.EditOriginPermission, "R", withBoth), autoSave: true);
            await _grants.InsertAsync(new PermissionGrant(_guid.Create(), "Arily.Lots.Delete", "R", withoutCreate), autoSave: true);
        });

        await WithUnitOfWorkAsync(() => _seed.SeedAsync(new DataSeedContext(null)));
        await WithUnitOfWorkAsync(() => _seed.SeedAsync(new DataSeedContext(null)));

        var edit = await WithUnitOfWorkAsync(async () =>
            (await _grants.GetListAsync())
                .Where(g => g.Name == LotEditOriginPermissionDataSeedContributor.EditOriginPermission)
                .ToList());

        edit.Count(g => g.ProviderName == "R" && g.ProviderKey == withCreate).ShouldBe(1);
        edit.Count(g => g.ProviderName == "U" && g.ProviderKey == userWithCreate).ShouldBe(1);
        edit.Count(g => g.ProviderName == "R" && g.ProviderKey == withBoth).ShouldBe(1);
        edit.Count(g => g.ProviderKey == withoutCreate).ShouldBe(0);
    }
}
