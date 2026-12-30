using Microsoft.Extensions.Configuration;

namespace Arily.Notifications;

/// <summary>
/// Mẫu ZNS của tin giá hẹn đọc từ cấu hình (Zalo:Templates:PriceCommitmentSent/Cancelled), không thêm cột vào
/// TenantNotificationSetting. OA và access token vẫn lấy từ cấu hình của tenant.
/// </summary>
public static class NotificationTemplateConfig
{
    public const string SentKey = "Zalo:Templates:PriceCommitmentSent";
    public const string CancelledKey = "Zalo:Templates:PriceCommitmentCancelled";

    public static bool IsConfigBased(string templateCode)
        => templateCode == NotificationOutbox.TemplatePriceCommitmentSentV1
           || templateCode == NotificationOutbox.TemplatePriceCommitmentCancelledV1;

    /// <summary>Mã mẫu ZNS theo loại thông báo. Loại dựa trên cấu hình không bao giờ rơi về mẫu phiếu cân.</summary>
    public static string? ResolveTemplateId(IConfiguration configuration, TenantNotificationSetting setting, string templateCode)
    {
        if (!IsConfigBased(templateCode))
            return setting.ZnsTemplateIdFor(templateCode);

        var key = templateCode == NotificationOutbox.TemplatePriceCommitmentSentV1 ? SentKey : CancelledKey;
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public static bool IsZnsConfiguredFor(IConfiguration configuration, TenantNotificationSetting setting, string templateCode)
        => !IsConfigBased(templateCode)
            ? setting.IsZnsConfiguredFor(templateCode)
            : !string.IsNullOrEmpty(setting.ZnsOaId) && setting.HasZnsAccessToken && !setting.ZnsNeedsReconnect
              && !string.IsNullOrEmpty(ResolveTemplateId(configuration, setting, templateCode));
}
