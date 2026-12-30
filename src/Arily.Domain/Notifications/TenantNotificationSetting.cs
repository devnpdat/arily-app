using System;
using System.Collections.Generic;
using System.Linq;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Notifications;

/// <summary>Cấu hình thông báo của tenant (1 dòng/tenant, P1-01 §3.4). Token ZNS chỉ lưu dạng mã hoá, không trả ra DTO.</summary>
public class TenantNotificationSetting : AuditedAggregateRoot<Guid>, IMultiTenant
{
    public const string DefaultChannelsOrder = "ZaloZns,PrintOnly";
    public const int ChannelsOrderMaxLength = 100;
    public const int ZnsOaIdMaxLength = 100;
    public const int ZnsTemplateIdMaxLength = 100;
    public const int DefaultRetentionMonths = 12;

    public Guid? TenantId { get; private set; }
    public string EnabledChannelsOrder { get; private set; } = DefaultChannelsOrder;
    public string? ZnsOaId { get; private set; }
    public string? ZnsTemplateIdTicket { get; private set; }

    /// <summary>Mẫu ZNS riêng cho link công nợ (P1-02b). Chưa cấu hình thì link công nợ không đi qua ZNS.</summary>
    public string? ZnsTemplateIdDebtLink { get; private set; }

    /// <summary>Mẫu ZNS riêng cho kết quả khiếu nại (P1-03c). Chưa cấu hình thì tin kết quả không đi qua ZNS.</summary>
    public string? ZnsTemplateIdDisputeResult { get; private set; }
    /// <summary>Mẫu ZNS riêng cho tin báo giá (P1-05b). Chưa cấu hình thì tin báo giá không đi qua ZNS.</summary>
    public string? ZnsTemplateIdPriceAlert { get; private set; }

    /// <summary>
    /// Thương lái phải chủ động bật báo giá (mặc định tắt): Zalo có thể coi tin giá là tin quảng bá.
    /// </summary>
    public bool PriceAlertEnabled { get; private set; }
    public string? ZnsAccessTokenEncrypted { get; private set; }

    /// <summary>Refresh token mã hoá (W-07). Dùng 1 lần: mỗi lần refresh phải thay bằng token mới trả về.</summary>
    public string? ZnsRefreshTokenEncrypted { get; private set; }
    public DateTime? ZnsAccessTokenExpiresAt { get; private set; }
    public DateTime? ZnsRefreshTokenExpiresAt { get; private set; }
    public ZnsTokenStatus ZnsTokenStatus { get; private set; } = ZnsTokenStatus.Ok;
    public int RetentionMonthsLog { get; private set; } = DefaultRetentionMonths;
    public bool IsEnabled { get; private set; }

    protected TenantNotificationSetting() { }

    public TenantNotificationSetting(Guid id, Guid? tenantId) : base(id)
    {
        TenantId = tenantId;
    }

    public bool HasZnsAccessToken => !string.IsNullOrEmpty(ZnsAccessTokenEncrypted);

    public void Update(
        string enabledChannelsOrder,
        string? znsOaId,
        string? znsTemplateIdTicket,
        int retentionMonthsLog,
        bool isEnabled,
        string? znsTemplateIdDebtLink = null,
        string? znsTemplateIdDisputeResult = null,
        bool priceAlertEnabled = false,
        string? znsTemplateIdPriceAlert = null)
    {
        PriceAlertEnabled = priceAlertEnabled;
        ZnsTemplateIdPriceAlert = string.IsNullOrWhiteSpace(znsTemplateIdPriceAlert) ? null : znsTemplateIdPriceAlert.Trim();
        ZnsTemplateIdDebtLink = string.IsNullOrWhiteSpace(znsTemplateIdDebtLink) ? null : znsTemplateIdDebtLink.Trim();
        ZnsTemplateIdDisputeResult = string.IsNullOrWhiteSpace(znsTemplateIdDisputeResult) ? null : znsTemplateIdDisputeResult.Trim();
        EnabledChannelsOrder = enabledChannelsOrder;
        ZnsOaId = string.IsNullOrWhiteSpace(znsOaId) ? null : znsOaId.Trim();
        ZnsTemplateIdTicket = string.IsNullOrWhiteSpace(znsTemplateIdTicket) ? null : znsTemplateIdTicket.Trim();
        RetentionMonthsLog = retentionMonthsLog;
        IsEnabled = isEnabled;
    }

    /// <summary>Đặt token đã mã hoá (giữ nguyên hành vi cũ, không đụng thông tin OAuth).</summary>
    public void SetZnsAccessTokenEncrypted(string encrypted)
    {
        ZnsAccessTokenEncrypted = encrypted;
    }

    public bool HasZnsRefreshToken => !string.IsNullOrEmpty(ZnsRefreshTokenEncrypted);

    public bool ZnsNeedsReconnect => ZnsTokenStatus == ZnsTokenStatus.NeedsReconnect;

    /// <summary>Dán token tay (cách cũ): xoá thông tin OAuth cũ để không refresh nhầm.</summary>
    public void SetManualZnsAccessTokenEncrypted(string encrypted)
    {
        ZnsAccessTokenEncrypted = encrypted;
        ZnsRefreshTokenEncrypted = null;
        ZnsAccessTokenExpiresAt = null;
        ZnsRefreshTokenExpiresAt = null;
        ZnsTokenStatus = ZnsTokenStatus.Ok;
    }

    /// <summary>Lưu cặp token mới (đổi code hoặc refresh xoay vòng), đặt trạng thái Ok.</summary>
    public void SetZnsOAuthTokens(
        string accessTokenEncrypted, string refreshTokenEncrypted,
        DateTime accessExpiresAt, DateTime refreshExpiresAt)
    {
        ZnsAccessTokenEncrypted = accessTokenEncrypted;
        ZnsRefreshTokenEncrypted = refreshTokenEncrypted;
        ZnsAccessTokenExpiresAt = accessExpiresAt;
        ZnsRefreshTokenExpiresAt = refreshExpiresAt;
        ZnsTokenStatus = ZnsTokenStatus.Ok;
    }

    public void MarkZnsNeedsReconnect() => ZnsTokenStatus = ZnsTokenStatus.NeedsReconnect;

    /// <summary>Token OAuth sắp hết hạn trong vòng <paramref name="window"/> (hoặc đã hết). Token dán tay không có hạn nên false.</summary>
    public bool ZnsAccessTokenExpiresWithin(DateTime now, TimeSpan window)
        => HasZnsRefreshToken && ZnsAccessTokenExpiresAt.HasValue && ZnsAccessTokenExpiresAt.Value <= now.Add(window);

    /// <summary>Đủ OA, mẫu và token (chưa xét trạng thái token). Dùng khi kiểm tra cấu hình lúc lưu settings.</summary>
    public bool ZnsHasCredentials => !string.IsNullOrEmpty(ZnsOaId) && !string.IsNullOrEmpty(ZnsTemplateIdTicket) && HasZnsAccessToken;

    /// <summary>Dùng được để gửi: đủ cấu hình và token chưa bị đánh dấu cần kết nối lại.</summary>
    public bool ZnsConfigured => ZnsHasCredentials && !ZnsNeedsReconnect;

    /// <summary>Mã mẫu ZNS theo loại thông báo; null nếu loại đó chưa cấu hình mẫu.</summary>
    public string? ZnsTemplateIdFor(string templateCode)
        => templateCode switch
        {
            NotificationOutbox.TemplateDebtLinkV1 => ZnsTemplateIdDebtLink,
            NotificationOutbox.TemplateDisputeResultV1 => ZnsTemplateIdDisputeResult,
            NotificationOutbox.TemplatePriceAlertV1 => ZnsTemplateIdPriceAlert,
            _ => ZnsTemplateIdTicket
        };

    /// <summary>Đủ OA, token và mẫu của đúng loại thông báo để gửi ZNS.</summary>
    public bool IsZnsConfiguredFor(string templateCode)
        => !string.IsNullOrEmpty(ZnsOaId) && HasZnsAccessToken && !ZnsNeedsReconnect
           && !string.IsNullOrEmpty(ZnsTemplateIdFor(templateCode));

    /// <summary>Danh sách kênh theo thứ tự ưu tiên; bỏ qua tên lạ và trùng.</summary>
    public IReadOnlyList<NotificationChannel> GetChannels() => ParseChannels(EnabledChannelsOrder);

    public static List<NotificationChannel> ParseChannels(string? order)
    {
        var result = new List<NotificationChannel>();
        foreach (var part in (order ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<NotificationChannel>(part, true, out var ch) && Enum.IsDefined(ch) && !result.Contains(ch))
                result.Add(ch);
        }
        return result;
    }

    public static bool IsValidOrder(string? order)
    {
        if (string.IsNullOrWhiteSpace(order) || order.Length > ChannelsOrderMaxLength)
            return false;
        var parts = order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length > 0 && parts.All(p => Enum.TryParse<NotificationChannel>(p, true, out var ch) && Enum.IsDefined(ch));
    }
}
