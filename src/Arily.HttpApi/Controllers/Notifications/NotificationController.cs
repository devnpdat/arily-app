using System;
using System.Threading.Tasks;
using Arily.Notifications;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Notifications;

/// <summary>Thông báo cho nông dân. Không log SĐT hay token.</summary>
[ApiController]
[Route("api/app/notifications")]
[Authorize(ArilyPermissions.Notifications.Default)]
public class NotificationController : ArilyController
{
    private readonly INotificationAppService _appService;
    private readonly ILogger<NotificationController> _logger;

    public NotificationController(INotificationAppService appService, ILogger<NotificationController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<PagedResultDto<NotificationDto>> GetListAsync([FromQuery] GetNotificationListInput input)
    {
        _logger.LogInformation("GetNotifications: ticketId={TicketId} farmerId={FarmerId} status={Status}",
            input.WeighingTicketId, input.FarmerId, input.Status);
        return await _appService.GetListAsync(input);
    }

    [HttpPost("{id:guid}/resend")]
    [Authorize(ArilyPermissions.Notifications.Resend)]
    public async Task<NotificationDto> ResendAsync(Guid id)
    {
        _logger.LogInformation("ResendNotification: id={Id}", id);
        return await _appService.ResendAsync(id);
    }
}

[ApiController]
[Route("api/app/notification-settings")]
[Authorize(ArilyPermissions.Notifications.Settings)]
public class NotificationSettingController : ArilyController
{
    private readonly INotificationSettingAppService _appService;
    private readonly ILogger<NotificationSettingController> _logger;

    public NotificationSettingController(INotificationSettingAppService appService, ILogger<NotificationSettingController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<TenantNotificationSettingDto> GetAsync() => await _appService.GetAsync();

    [HttpPut]
    public async Task<TenantNotificationSettingDto> UpdateAsync([FromBody] UpdateTenantNotificationSettingInput input)
    {
        // Không log input: có chứa access token.
        _logger.LogInformation("UpdateNotificationSetting");
        return await _appService.UpdateAsync(input);
    }

    /// <summary>URL uỷ quyền Zalo OA (OAuth v4 + PKCE). Cần đăng nhập.</summary>
    [HttpGet("zalo/connect-url")]
    public async Task<ZaloConnectUrlDto> GetZaloConnectUrlAsync([FromServices] IZaloOAuthAppService oauth)
    {
        _logger.LogInformation("GetZaloConnectUrl");
        return await oauth.GetConnectUrlAsync();
    }
}

/// <summary>Callback OAuth Zalo: không cần đăng nhập, xác thực bằng state dùng 1 lần. Không log code/state/token.</summary>
[ApiController]
[Route("api/zalo/oauth")]
[AllowAnonymous]
[EnableRateLimiting(Arily.Controllers.FarmerLinks.FarmerPortalController.PolicyName)] // cùng policy theo IP với /verify
public class ZaloOAuthCallbackController : ArilyController
{
    private readonly IZaloOAuthAppService _appService;
    private readonly ILogger<ZaloOAuthCallbackController> _logger;

    public ZaloOAuthCallbackController(IZaloOAuthAppService appService, ILogger<ZaloOAuthCallbackController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet("callback")]
    public async Task<ZaloOAuthCallbackResultDto> CallbackAsync([FromQuery] string? code, [FromQuery] string? state)
    {
        _logger.LogInformation("ZaloOAuthCallback");
        return await _appService.HandleCallbackAsync(code, state);
    }
}
