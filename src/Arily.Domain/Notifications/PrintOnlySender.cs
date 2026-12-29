using System;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

/// <summary>Kênh "cần in phiếu giấy": không gọi mạng, chỉ đánh dấu đã xử lý.</summary>
[ExposeServices(typeof(INotificationSender), typeof(PrintOnlySender))]
public class PrintOnlySender :INotificationSender, ITransientDependency
{
    public NotificationChannel Channel => NotificationChannel.PrintOnly;

    public Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default) => Task.FromResult(true);

    public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default)
        => Task.FromResult(SendResult.Ok(providerCode: "PRINT_ONLY"));
}
