using System.Threading.Tasks;
using Arily.Disputes;
using Volo.Abp;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Account;
using Volo.Abp.AutoMapper;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;

namespace Arily;

[DependsOn(
    typeof(ArilyDomainModule),
    typeof(AbpAccountApplicationModule),
    typeof(ArilyApplicationContractsModule),
    typeof(AbpIdentityApplicationModule),
    typeof(AbpPermissionManagementApplicationModule),
    typeof(AbpTenantManagementApplicationModule),
    typeof(AbpFeatureManagementApplicationModule),
    typeof(AbpSettingManagementApplicationModule)
    )]
public class ArilyApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpAutoMapperOptions>(options =>
        {
            options.AddMaps<ArilyApplicationModule>();
        });
    }

    public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        await context.AddBackgroundWorkerAsync<DisputeOverdueWorker>();
        await context.AddBackgroundWorkerAsync<Arily.Notifications.NotificationDispatchWorker>();
        await context.AddBackgroundWorkerAsync<Arily.Notifications.ZaloTokenRefreshWorker>();
        await context.AddBackgroundWorkerAsync<Arily.Collection.FarmerMediaOrphanCleanupWorker>();
        await context.AddBackgroundWorkerAsync<Arily.EInvoicing.EInvoiceRetryWorker>();
    }
}
