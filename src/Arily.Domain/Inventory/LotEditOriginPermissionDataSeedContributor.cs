using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;

namespace Arily.Inventory;

/// <summary>
/// Quyền sửa nguồn gốc lô tách khỏi Lots.Create (P3-02). Cấp Lots.EditOrigin cho mọi role/user (theo tenant)
/// đang có Lots.Create mà chưa có EditOrigin, để không ai mất quyền sau khi đổi. Chạy lại được: đã có thì bỏ qua.
/// Dùng chuỗi tên quyền vì Domain không tham chiếu Application.Contracts.
/// </summary>
public class LotEditOriginPermissionDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    public const string CreatePermission = "Arily.Lots.Create";
    public const string EditOriginPermission = "Arily.Lots.EditOrigin";

    private readonly IPermissionGrantRepository _grantRepository;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ICurrentTenant _currentTenant;

    public LotEditOriginPermissionDataSeedContributor(
        IPermissionGrantRepository grantRepository,
        IGuidGenerator guidGenerator,
        ICurrentTenant currentTenant)
    {
        _grantRepository = grantRepository;
        _guidGenerator = guidGenerator;
        _currentTenant = currentTenant;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        using (_currentTenant.Change(context.TenantId))
        {
            var grants = await _grantRepository.GetListAsync();

            var alreadyHave = grants
                .Where(g => g.Name == EditOriginPermission)
                .Select(g => (g.ProviderName, g.ProviderKey))
                .ToHashSet();

            foreach (var g in grants.Where(x => x.Name == CreatePermission)
                         .Where(x => !alreadyHave.Contains((x.ProviderName, x.ProviderKey))))
            {
                await _grantRepository.InsertAsync(
                    new PermissionGrant(_guidGenerator.Create(), EditOriginPermission, g.ProviderName, g.ProviderKey,
                        context.TenantId),
                    autoSave: true);
                alreadyHave.Add((g.ProviderName, g.ProviderKey));
            }
        }
    }
}
