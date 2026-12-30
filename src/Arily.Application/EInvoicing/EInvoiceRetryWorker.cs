using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Arily.EInvoicing;

/// <summary>
/// Định kỳ thử lại hoá đơn điện tử gửi lỗi, lần lượt từng tenant (tối đa 50 hoá đơn mỗi tenant mỗi lượt).
/// Cấu hình: App:EInvoice:RetryEnabled (mặc định true), RetryIntervalSeconds (300), MaxRetries (5).
/// Log chỉ có Id tenant, Id hoá đơn và mã lỗi.
/// </summary>
public class EInvoiceRetryWorker : AsyncPeriodicBackgroundWorkerBase
{
    public const string EnabledKey = "App:EInvoice:RetryEnabled";
    public const string IntervalKey = "App:EInvoice:RetryIntervalSeconds";
    public const string MaxRetriesKey = "App:EInvoice:MaxRetries";
    public const int DefaultIntervalSeconds = 300;
    public const int DefaultMaxRetries = 5;
    public const int BatchSize = 50;

    public EInvoiceRetryWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        Timer.Period = (int)TimeSpan.FromSeconds(ReadPositive(configuration, IntervalKey, DefaultIntervalSeconds)).TotalMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var configuration = workerContext.ServiceProvider.GetRequiredService<IConfiguration>();
        if (!configuration.GetValue(EnabledKey, true))
            return;

        var maxRetries = Math.Min(ReadPositive(configuration, MaxRetriesKey, DefaultMaxRetries), 100);

        var tenantStore = workerContext.ServiceProvider.GetRequiredService<ITenantStore>();
        var currentTenant = workerContext.ServiceProvider.GetRequiredService<ICurrentTenant>();
        var manager = workerContext.ServiceProvider.GetRequiredService<EInvoiceManager>();
        var clock = workerContext.ServiceProvider.GetRequiredService<IClock>();

        var tenants = await tenantStore.GetListAsync();
        foreach (var tenant in tenants)
        {
            try
            {
                using (currentTenant.Change(tenant.Id))
                {
                    var result = await manager.RetryDueAsync(clock.Now, maxRetries, BatchSize);
                    if (result.Processed > 0)
                        Logger.LogInformation(
                            "EInvoiceRetryWorker: tenant={TenantId} processed={Processed} issued={Issued} failed={Failed} skipped={Skipped}",
                            tenant.Id, result.Processed, result.Issued, result.Failed, result.Skipped);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("EInvoiceRetryWorker failed: tenant={TenantId} {ErrorType}", tenant.Id, ex.GetType().Name);
            }
        }
    }

    private static int ReadPositive(IConfiguration configuration, string key, int fallback)
    {
        var value = configuration.GetValue<int?>(key);
        return value is > 0 ? value.Value : fallback;
    }
}
