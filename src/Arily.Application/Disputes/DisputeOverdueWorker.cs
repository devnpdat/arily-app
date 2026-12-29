using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Arily.Disputes;

/// <summary>Mỗi giờ đánh dấu IsOverdue cho khiếu nại quá hạn, lần lượt từng tenant (và host nếu có dữ liệu).</summary>
public class DisputeOverdueWorker : AsyncPeriodicBackgroundWorkerBase
{
    public DisputeOverdueWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromHours(1).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var tenantStore = workerContext.ServiceProvider.GetRequiredService<ITenantStore>();
        var currentTenant = workerContext.ServiceProvider.GetRequiredService<ICurrentTenant>();
        var uowManager = workerContext.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var manager = workerContext.ServiceProvider.GetRequiredService<DisputeManager>();
        var clock = workerContext.ServiceProvider.GetRequiredService<IClock>();

        var tenants = await tenantStore.GetListAsync();
        foreach (var tenant in tenants)
        {
            try
            {
                using (currentTenant.Change(tenant.Id))
                using (var uow = uowManager.Begin(requiresNew: true, isTransactional: true))
                {
                    var marked = await manager.MarkOverdueAsync(clock.Now);
                    await uow.CompleteAsync();
                    if (marked > 0)
                        Logger.LogInformation("DisputeOverdueWorker: tenant={TenantId} marked={Marked}", tenant.Id, marked);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "DisputeOverdueWorker failed: tenant={TenantId}", tenant.Id);
            }
        }
    }
}
