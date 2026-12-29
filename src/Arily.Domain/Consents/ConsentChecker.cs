using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace Arily.Consents;

public class ConsentChecker : IConsentChecker, ITransientDependency
{
    private readonly IRepository<ConsentRecord, Guid> _repository;
    private readonly IConsentCache _cache;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly ICurrentTenant _currentTenant;
    private readonly IClock _clock;

    public ConsentChecker(
        IRepository<ConsentRecord, Guid> repository,
        IConsentCache cache,
        IAsyncQueryableExecuter executer,
        ICurrentTenant currentTenant,
        IClock clock)
    {
        _repository = repository;
        _cache = cache;
        _executer = executer;
        _currentTenant = currentTenant;
        _clock = clock;
    }

    public async Task<bool> HasConsentAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
    {
        var tenantId = _currentTenant.Id;

        var cached = await _cache.TryGetAsync(tenantId, farmerId, purpose, channel);
        if (cached.HasValue)
            return cached.Value;

        var now = _clock.Now;
        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId && x.Purpose == purpose && x.Channel == channel)
            .Where(ConsentRecord.IsValidAt(now));
        var has = await _executer.AnyAsync(query);

        await _cache.SetAsync(tenantId, farmerId, purpose, channel, has);
        return has;
    }
}
