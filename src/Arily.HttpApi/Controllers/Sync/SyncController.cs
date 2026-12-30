using System.Threading.Tasks;
using Arily.Sync;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.Sync;

/// <summary>
/// Đồng bộ offline cho app thương lái (P2-01). Quyền được kiểm theo từng item / từng loại dữ liệu trong service.
/// </summary>
[ApiController]
[Route("api/app/sync")]
[Authorize]
public class SyncController : ArilyController
{
    private readonly ISyncAppService _syncAppService;
    private readonly ILogger<SyncController> _logger;

    public SyncController(ISyncAppService syncAppService, ILogger<SyncController> logger)
    {
        _syncAppService = syncAppService;
        _logger = logger;
    }

    [HttpPost("push")]
    public async Task<SyncPushResultDto> PushAsync([FromBody] SyncPushInput input)
    {
        _logger.LogInformation("SyncPush: items={Count}", input?.Items?.Count ?? 0);
        return await _syncAppService.PushAsync(input!);
    }

    [HttpGet("pull")]
    public async Task<SyncPullResultDto> PullAsync([FromQuery] SyncPullInput input)
    {
        _logger.LogInformation("SyncPull: since={Since} take={Take}", input?.Since, input?.Take);
        return await _syncAppService.PullAsync(input!);
    }
}
