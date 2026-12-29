using System;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

/// <summary>Chưa có nhà cung cấp SMS brandname (roadmap mục 6 câu 2): luôn không khả dụng nên bị bỏ qua khi chọn kênh.</summary>
[ExposeServices(typeof(INotificationSender), typeof(SmsBrandnameSender))]
public class SmsBrandnameSender :INotificationSender, ITransientDependency
{
    public NotificationChannel Channel => NotificationChannel.SmsBrandname;

    public Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default) => Task.FromResult(false);

    public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default)
        => Task.FromResult(SendResult.Fail(NotificationFailureKind.Permanent, "SMS_NOT_IMPLEMENTED", "SMS brandname chưa được hỗ trợ."));
}
