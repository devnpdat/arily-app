using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace Arily.Finance;

/// <summary>P2-02: cấp số bảng kê BK-{năm}-{4 chữ số} theo tenant/năm, an toàn khi đồng thời (cùng cách với PriceCommitmentManager).</summary>
public class PurchaseStatementManager : DomainService
{
    private static readonly TimeSpan NumberLockTimeout = TimeSpan.FromSeconds(10);

    private readonly IRepository<PurchaseStatement, Guid> _repository;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly IDataFilter _dataFilter;

    public PurchaseStatementManager(
        IRepository<PurchaseStatement, Guid> repository,
        IAbpDistributedLock distributedLock,
        IDataFilter dataFilter)
    {
        _repository = repository;
        _distributedLock = distributedLock;
        _dataFilter = dataFilter;
    }

    /// <summary>
    /// Giữ khoá phân tán đến hết UoW hiện tại (nên số vừa cấp được commit trước khi request khác lấy số kế tiếp).
    /// Unique index (TenantId, No) là chốt chặn cuối nếu khoá phân tán không hiệu lực.
    /// </summary>
    public async Task<string> NextNoAsync()
    {
        var year = VietnamDate.Today(Clock.Now).Year;
        var key = $"PurchaseStatementNo:{CurrentTenant.Id}:{year}";
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;

        if (uow == null || !uow.Items.ContainsKey(key))
        {
            var handle = await _distributedLock.TryAcquireAsync(key, NumberLockTimeout);
            if (handle == null)
                throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementNumberGenerationFailed);

            if (uow == null)
            {
                await handle.DisposeAsync();
            }
            else
            {
                uow.Items[key] = handle;
                uow.Disposed += (_, _) =>
                {
                    try
                    {
                        handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    }
                    catch (Exception ex)
                    {
                        // Khoá sẽ tự hết hạn; không ném lỗi từ handler dispose của UoW.
                        Logger.LogWarning(ex, "Release lock {LockKey} failed", key);
                    }
                };
            }
        }

        var prefix = $"BK-{year}-";
        List<string> numbers;
        // Tính cả bản ghi đã xoá mềm để không dùng lại số cũ (dễ đối chiếu chứng từ).
        using (_dataFilter.Disable<ISoftDelete>())
        {
            var query = await _repository.GetQueryableAsync();
            numbers = await AsyncExecuter.ToListAsync(
                query.Where(x => x.No.StartsWith(prefix))
                    // Sắp theo độ dài trước: qua 9999 thì "10000" dài hơn "9999" nên vẫn là số lớn nhất.
                    .OrderByDescending(x => x.No.Length)
                    .ThenByDescending(x => x.No)
                    .Select(x => x.No)
                    .Take(1));
        }

        var last = 0;
        if (numbers.Count == 1
            && int.TryParse(numbers[0].AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            last = parsed;

        return prefix + (last + 1).ToString("D4", CultureInfo.InvariantCulture);
    }
}
