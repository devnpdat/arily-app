using System;
using System.Threading.Tasks;
using Arily.Notifications;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
}
