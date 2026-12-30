using System;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;

namespace Arily.Privacy;

/// <summary>
/// Mã hoá dữ liệu cũ (SĐT/địa chỉ còn dạng rõ) và điền PhoneHash, theo lô 500, bỏ lọc tenant. Idempotent:
/// dòng đã mã hoá và đã có PhoneHash không bị chọn lại. Chạy bởi DbMigrator.
/// </summary>
public class PiiDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    public const int BatchSize = 500;

    private readonly IPiiDataMigrator _migrator;
    private readonly IUnitOfWorkManager _uowManager;

    public PiiDataSeedContributor(IPiiDataMigrator migrator, IUnitOfWorkManager uowManager)
    {
        _migrator = migrator;
        _uowManager = uowManager;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        await RunAsync((after, size) => _migrator.RewriteFarmersBatchAsync(after, size));
        await RunAsync((after, size) => _migrator.RewriteCustomersBatchAsync(after, size));
        await RunAsync((after, size) => _migrator.RewriteGardensBatchAsync(after, size));
    }

    private async Task RunAsync(Func<Guid?, int, Task<(int Rewritten, Guid? LastId)>> batch)
    {
        Guid? after = null;
        while (true)
        {
            Guid? last;
            using (var uow = _uowManager.Begin(requiresNew: true, isTransactional: true))
            {
                (_, last) = await batch(after, BatchSize);
                await uow.CompleteAsync();
            }

            if (last == null)
                break;
            after = last;
        }
    }
}
