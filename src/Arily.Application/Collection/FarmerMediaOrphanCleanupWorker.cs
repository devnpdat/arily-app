using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Threading;
using Volo.Abp.Timing;

namespace Arily.Collection;

/// <summary>
/// P3-05b: định kỳ xoá tệp ảnh/ghi âm nông dân không còn attachment (mặc định mỗi 24 giờ, tệp cũ hơn 24 giờ, tối đa 500 tệp/lượt).
/// Cấu hình: <c>App:MediaStorage:OrphanCleanupEnabled</c> (mặc định true), <c>App:MediaStorage:OrphanCleanupIntervalHours</c> (mặc định 24).
/// Log chỉ ghi số lượng, không ghi tên tệp.
/// </summary>
public class FarmerMediaOrphanCleanupWorker : AsyncPeriodicBackgroundWorkerBase
{
    public const string EnabledConfigKey = "App:MediaStorage:OrphanCleanupEnabled";
    public const string IntervalHoursConfigKey = "App:MediaStorage:OrphanCleanupIntervalHours";
    public const int DefaultIntervalHours = 24;

    public FarmerMediaOrphanCleanupWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory, IConfiguration configuration)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = (int)TimeSpan.FromHours(ResolveIntervalHours(configuration)).TotalMilliseconds;
    }

    public static bool IsEnabled(IConfiguration configuration)
        => !bool.TryParse(configuration[EnabledConfigKey], out var enabled) || enabled;

    public static int ResolveIntervalHours(IConfiguration configuration)
        => int.TryParse(configuration[IntervalHoursConfigKey], out var hours) && hours is > 0 and <= 24 * 30
            ? hours
            : DefaultIntervalHours;

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var configuration = workerContext.ServiceProvider.GetRequiredService<IConfiguration>();
        if (!IsEnabled(configuration))
            return;

        try
        {
            var cleaner = workerContext.ServiceProvider.GetRequiredService<FarmerMediaOrphanCleaner>();
            var clock = workerContext.ServiceProvider.GetRequiredService<IClock>();
            var deleted = await cleaner.CleanAsync(clock.Now.ToUniversalTime());
            if (deleted > 0)
                Logger.LogInformation("FarmerMediaOrphanCleanupWorker: deleted={Deleted}", deleted);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "FarmerMediaOrphanCleanupWorker failed");
        }
    }
}
