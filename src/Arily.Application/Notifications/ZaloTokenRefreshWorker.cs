using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;

namespace Arily.Notifications;

/// <summary>Mỗi 30 phút làm mới token Zalo OA sắp hết hạn (còn dưới 1 giờ) của từng tenant. Không log token.</summary>
public class ZaloTokenRefreshWorker : AsyncPeriodicBackgroundWorkerBase
{
    public ZaloTokenRefreshWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromMinutes(30).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var tenantStore = workerContext.ServiceProvider.GetRequiredService<ITenantStore>();
        var currentTenant = workerContext.ServiceProvider.GetRequiredService<ICurrentTenant>();
        var refresher = workerContext.ServiceProvider.GetRequiredService<ZaloTokenRefresher>();

        var tenantIds = new List<Guid?> { null };
        var tenants = await tenantStore.GetListAsync();
        tenantIds.AddRange(tenants.Select(t => (Guid?)t.Id));

        foreach (var tenantId in tenantIds)
        {
            try
            {
                using (currentTenant.Change(tenantId))
                {
                    var result = await refresher.RefreshDueAsync();
                    if (result.Status is ZaloRefreshStatus.Refreshed or ZaloRefreshStatus.NeedsReconnect)
                        Logger.LogInformation("ZaloTokenRefreshWorker: tenant={TenantId} status={Status}", tenantId, result.Status);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("ZaloTokenRefreshWorker failed: tenant={TenantId} {Type}", tenantId, ex.GetType().Name);
            }
        }
    }
}
