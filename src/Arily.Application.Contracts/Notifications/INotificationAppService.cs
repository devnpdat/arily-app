using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Notifications;

public interface INotificationAppService : IApplicationService
{
    Task<PagedResultDto<NotificationDto>> GetListAsync(GetNotificationListInput input);

    /// <summary>Gửi lại thông báo đã lỗi/đã huỷ. Vẫn kiểm tra consent, tối đa 5 lần/phiếu/ngày.</summary>
    Task<NotificationDto> ResendAsync(Guid id);
}

public interface INotificationSettingAppService : IApplicationService
{
    Task<TenantNotificationSettingDto> GetAsync();

    Task<TenantNotificationSettingDto> UpdateAsync(UpdateTenantNotificationSettingInput input);
}
