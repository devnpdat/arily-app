using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Arily.Sync;

/// <summary>Đồng bộ offline cho app thương lái (P2-01).</summary>
public interface ISyncAppService : IApplicationService
{
    Task<SyncPushResultDto> PushAsync(SyncPushInput input);

    Task<SyncPullResultDto> PullAsync(SyncPullInput input);
}
