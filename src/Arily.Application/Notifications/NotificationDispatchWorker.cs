using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Arily.Notifications;

/// <summary>Mỗi 5 giây gửi các thông báo đến hạn, lần lượt từng tenant.</summary>
public class NotificationDispatchWorker : AsyncPeriodicBackgroundWorkerBase
{
    public NotificationDispatchWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromSeconds(5).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var tenantStore = workerContext.ServiceProvider.GetRequiredService<ITenantStore>();
        var currentTenant = workerContext.ServiceProvider.GetRequiredService<ICurrentTenant>();
        var uowManager = workerContext.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var dispatcher = workerContext.ServiceProvider.GetRequiredService<NotificationDispatcher>();
        var clock = workerContext.ServiceProvider.GetRequiredService<IClock>();

        // Host (TenantId null) trước, rồi tới từng tenant.
        var tenantIds = new List<Guid?> { null };
        var tenants = await tenantStore.GetListAsync();
        tenantIds.AddRange(tenants.Select(t => (Guid?)t.Id));

        foreach (var tenantId in tenantIds)
        {
            try
            {
                using (currentTenant.Change(tenantId))
                using (var uow = uowManager.Begin(requiresNew: true, isTransactional: false))
                {
                    var count = await dispatcher.ProcessDueAsync(clock.Now);
                    await uow.CompleteAsync();
                    if (count > 0)
                        Logger.LogInformation("NotificationDispatchWorker: tenant={TenantId} processed={Count}", tenantId, count);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "NotificationDispatchWorker failed: tenant={TenantId}", tenantId);
            }
        }
    }
}
