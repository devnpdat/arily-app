using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Notifications;

/// <summary>SĐT luôn ở dạng che (090****123). Không có trường nào chứa SĐT thô.</summary>
public class NotificationDto
{
    public Guid Id { get; set; }
    public Guid CorrelationId { get; set; }
    public NotificationChannel Channel { get; set; }
    public NotificationStatus Status { get; set; }
    public string TemplateCode { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public Guid FarmerId { get; set; }
    public string RecipientMasked { get; set; } = null!;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public NotificationFailureKind LastFailureKind { get; set; }
    public string? LastError { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime CreationTime { get; set; }
}

public class GetNotificationListInput : PagedResultRequestDto
{
    public Guid? WeighingTicketId { get; set; }
    public Guid? FarmerId { get; set; }
    public NotificationStatus? Status { get; set; }
}

public class TenantNotificationSettingDto
{
    public string EnabledChannelsOrder { get; set; } = null!;
    public string? ZnsOaId { get; set; }
    public string? ZnsTemplateIdTicket { get; set; }
    public string? ZnsTemplateIdDebtLink { get; set; }
    public string? ZnsTemplateIdDisputeResult { get; set; }
    public string? ZnsTemplateIdPriceAlert { get; set; }
    public bool PriceAlertEnabled { get; set; }

    /// <summary>Token ghi một chiều: API chỉ báo đã có hay chưa.</summary>
    public bool HasZnsAccessToken { get; set; }

    /// <summary>Kết nối qua OAuth (có refresh token). Không bao giờ trả token.</summary>
    public bool ZnsConnectedViaOAuth { get; set; }

    public ZnsTokenStatus ZnsTokenStatus { get; set; }

    /// <summary>true = refresh token hỏng/hết hạn, ZNS tạm ngưng và tin rơi về in giấy: cần kết nối lại Zalo OA.</summary>
    public bool ZnsNeedsReconnect { get; set; }
    public DateTime? ZnsAccessTokenExpiresAt { get; set; }
    public int RetentionMonthsLog { get; set; }
    public bool IsEnabled { get; set; }
}

public class ZaloConnectUrlDto
{
    /// <summary>URL uỷ quyền Zalo OA (đã gắn PKCE + state). Hiệu lực 10 phút, dùng 1 lần.</summary>
    public string Url { get; set; } = null!;
}

public class ZaloOAuthCallbackResultDto
{
    public bool Connected { get; set; }
}

public class UpdateTenantNotificationSettingInput
{
    [Required]
    [StringLength(100)]
    public string EnabledChannelsOrder { get; set; } = null!;

    [StringLength(100)]
    public string? ZnsOaId { get; set; }

    [StringLength(100)]
    public string? ZnsTemplateIdTicket { get; set; }

    [StringLength(100)]
    public string? ZnsTemplateIdDebtLink { get; set; }

    [StringLength(100)]
    public string? ZnsTemplateIdDisputeResult { get; set; }
    public string? ZnsTemplateIdPriceAlert { get; set; }

    /// <summary>Mặc định tắt: thương lái phải chủ động bật báo giá cho nông dân.</summary>
    public bool PriceAlertEnabled { get; set; }

    /// <summary>null hoặc rỗng = giữ token cũ.</summary>
    [StringLength(2000)]
    public string? ZnsAccessToken { get; set; }

    [Range(1, 120)]
    public int RetentionMonthsLog { get; set; } = 12;

    public bool IsEnabled { get; set; }
}
