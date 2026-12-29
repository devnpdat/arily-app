using System.Collections.Generic;
using System.Linq;
using Arily.Enums;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

public class NotificationSenderResolver : INotificationSenderResolver, ITransientDependency
{
    private readonly IReadOnlyList<INotificationSender> _senders;

    public NotificationSenderResolver(IEnumerable<INotificationSender> senders)
    {
        _senders = senders.ToList();
    }

    public INotificationSender? Resolve(NotificationChannel channel)
        => _senders.FirstOrDefault(x => x.Channel == channel);
}
