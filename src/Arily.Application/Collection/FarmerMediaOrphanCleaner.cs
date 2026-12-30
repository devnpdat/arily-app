using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Arily.Collection;

/// <summary>
/// P3-05b: xoá tệp trong <see cref="IFarmerMediaStore"/> không có attachment nào trỏ tới và cũ hơn <see cref="MinAge"/>.
/// Thư mục tệp dùng chung mọi tenant nên khoá attachment được lấy trên toàn bộ tenant (tắt bộ lọc tenant).
/// Anonymize đã xoá bản ghi attachment và tệp ngay, nên không cần xử lý riêng entry đã xoá mềm.
/// </summary>
public class FarmerMediaOrphanCleaner : ITransientDependency
{
    public const int DefaultMaxDeletesPerRun = 500;
    public static readonly TimeSpan MinAge = TimeSpan.FromHours(24);

    private readonly IFarmerMediaStore _store;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _attachments;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly IDataFilter _dataFilter;
    private readonly IUnitOfWorkManager _uowManager;

    public FarmerMediaOrphanCleaner(
        IFarmerMediaStore store,
        IRepository<FarmingDiaryAttachment, Guid> attachments,
        IAsyncQueryableExecuter executer,
        IDataFilter dataFilter,
        IUnitOfWorkManager uowManager)
    {
        _store = store;
        _attachments = attachments;
        _executer = executer;
        _dataFilter = dataFilter;
        _uowManager = uowManager;
    }

    /// <summary>Trả số tệp đã xoá (tối đa <paramref name="maxDeletes"/>, ưu tiên tệp cũ nhất).</summary>
    public async Task<int> CleanAsync(DateTime nowUtc, int maxDeletes = DefaultMaxDeletesPerRun, CancellationToken cancellationToken = default)
    {
        if (maxDeletes <= 0)
            return 0;

        // Liệt kê tệp trước, đọc khoá attachment sau: tệp vừa được gắn giữa hai bước vẫn nằm trong tập khoá.
        var files = await _store.ListAsync(cancellationToken);
        var cutoff = nowUtc - MinAge;
        var candidates = files.Where(x => x.LastModifiedUtc < cutoff).OrderBy(x => x.LastModifiedUtc).ToList();
        if (candidates.Count == 0)
            return 0;

        HashSet<string> referenced;
        using (var uow = _uowManager.Begin(requiresNew: true, isTransactional: false))
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var keys = await _executer.ToListAsync(
                (await _attachments.GetQueryableAsync()).Select(x => x.StorageKey));
            referenced = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            await uow.CompleteAsync(cancellationToken);
        }

        var deleted = 0;
        foreach (var file in candidates)
        {
            if (deleted >= maxDeletes)
                break;
            if (referenced.Contains(file.Key))
                continue;
            await _store.DeleteAsync(file.Key, cancellationToken);
            deleted++;
        }
        return deleted;
    }
}
