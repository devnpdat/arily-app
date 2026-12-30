using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Encryption;

namespace Arily.Notifications;

/// <summary>
/// Gửi ZNS qua Zalo Business API. KHÔNG ném lỗi: mọi kết quả trả qua <see cref="SendResult"/>.
/// Token và SĐT không bao giờ vào log. Cấu hình lấy từ TenantNotificationSetting của tenant hiện tại.
/// </summary>
[ExposeServices(typeof(INotificationSender), typeof(ZaloZnsSender))]
public class ZaloZnsSender :INotificationSender, ITransientDependency
{
    public const string HttpClientName = "ZaloZns";
    public const string DefaultBaseUrl = "https://business.openapi.zalo.me";
    public const string BaseUrlConfigKey = "Arily:ZaloZns:BaseUrl";

    private static readonly Regex PhoneLike = new(@"\+?\d[\d\s\.\-]{7,}\d", RegexOptions.Compiled);

    private readonly IZnsHttpClientFactory _httpClientFactory;
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IStringEncryptionService _encryption;
    private readonly IConfiguration _configuration;
    private readonly ICurrentTenant _currentTenant;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly ILogger<ZaloZnsSender> _logger;
    private readonly ZaloTokenRefresher _refresher;

    public ZaloZnsSender(
        IZnsHttpClientFactory httpClientFactory,
        IRepository<TenantNotificationSetting, Guid> settingRepository,
        IStringEncryptionService encryption,
        IConfiguration configuration,
        ICurrentTenant currentTenant,
        IAsyncQueryableExecuter executer,
        ILogger<ZaloZnsSender> logger,
        ZaloTokenRefresher refresher)
    {
        _refresher = refresher;
        _httpClientFactory = httpClientFactory;
        _settingRepository = settingRepository;
        _encryption = encryption;
        _configuration = configuration;
        _currentTenant = currentTenant;
        _executer = executer;
        _logger = logger;
    }

    public NotificationChannel Channel => NotificationChannel.ZaloZns;

    public async Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default)
    {
        using (_currentTenant.Change(tenantId))
        {
            var setting = await GetSettingAsync();
            return setting != null && setting.ZnsConfigured;
        }
    }

    public async Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var setting = await GetSettingAsync();
            if (setting == null || !NotificationTemplateConfig.IsZnsConfiguredFor(_configuration, setting, message.TemplateCode))
                return SendResult.Fail(NotificationFailureKind.Permanent, "NOT_CONFIGURED", "Chưa cấu hình Zalo ZNS.");

            var token = _encryption.Decrypt(setting.ZnsAccessTokenEncrypted!);
            if (string.IsNullOrEmpty(token))
                return SendResult.Fail(NotificationFailureKind.Permanent, "NOT_CONFIGURED", "Không đọc được access token.");

            // W-07: token OAuth còn dưới 1 giờ thì làm mới trước khi gửi.
            var useOAuth = setting.HasZnsRefreshToken;
            if (useOAuth && setting.ZnsAccessTokenExpiresWithin(DateTime.UtcNow, ZaloTokenRefresher.RefreshWindow))
            {
                var pre = await _refresher.RefreshIfExpiringAsync(ct);
                if (pre.Status == ZaloRefreshStatus.NeedsReconnect)
                    return NeedsReconnectResult();
                if (!string.IsNullOrEmpty(pre.AccessToken))
                    token = pre.AccessToken;
            }

            var body = JsonSerializer.Serialize(new
            {
                phone = PhoneNumberNormalizer.ToDigitsOnly(message.RecipientE164),
                template_id = NotificationTemplateConfig.ResolveTemplateId(_configuration, setting, message.TemplateCode),
                template_data = message.Params,
                // Zalo giới hạn độ dài tracking_id; IdempotencyKey dài ~100 ký tự nên dùng OutboxId (32 ký tự).
                tracking_id = message.OutboxId.ToString("N")
            });

            var baseUrl = (_configuration[BaseUrlConfigKey] ?? DefaultBaseUrl).TrimEnd('/');
            var result = await PostAsync(baseUrl, body, token, ct);

            // W-07: lỗi token thì làm mới 1 lần và gửi lại 1 lần. Refresh hỏng → NeedsReconnect (rơi về PrintOnly).
            if (!result.Success && useOAuth && IsTokenError(result))
            {
                var re = await _refresher.RefreshAfterTokenErrorAsync(token, ct);
                if (re.Status == ZaloRefreshStatus.NeedsReconnect)
                    return NeedsReconnectResult();
                if ((re.Status == ZaloRefreshStatus.Refreshed || re.Status == ZaloRefreshStatus.AlreadyFresh)
                    && !string.IsNullOrEmpty(re.AccessToken))
                    result = await PostAsync(baseUrl, body, re.AccessToken, ct);
            }

            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // HttpClient.Timeout.
            return SendResult.Fail(NotificationFailureKind.Transient, "TIMEOUT", "Hết thời gian chờ Zalo.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("ZaloZnsSender: lỗi mạng {Type}", ex.GetType().Name);
            return SendResult.Fail(NotificationFailureKind.Transient, "NETWORK", "Lỗi kết nối tới Zalo.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError("ZaloZnsSender: lỗi không mong đợi {Type}", ex.GetType().Name);
            return SendResult.Fail(NotificationFailureKind.Transient, "UNEXPECTED", "Lỗi không xác định khi gọi Zalo.");
        }
        finally
        {
            sw.Stop();
        }
    }

    private async Task<SendResult> PostAsync(string baseUrl, string body, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/message/template")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("access_token", token);

        using var client = _httpClientFactory.CreateClient();
        using var response = await client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        return Classify(response, text);
    }

    /// <summary>Mã lỗi token sai/hết hạn (-124, -216: chưa kiểm chứng với tài liệu Zalo).</summary>
    internal static bool IsTokenError(SendResult result) => result.ProviderCode is "-124" or "-216";

    internal const string NeedsReconnectCode = "NEEDS_RECONNECT";

    private static SendResult NeedsReconnectResult()
        => SendResult.Fail(NotificationFailureKind.Permanent, NeedsReconnectCode, "Cần kết nối lại Zalo OA.");

    /// <summary>
    /// Phân loại phản hồi. CẦN ĐỐI CHIẾU với tài liệu Zalo ZNS (bảng mã lỗi) trước khi chạy thật:
    /// các mã dưới đây là suy luận từ tài liệu công khai, chưa kiểm chứng.
    /// </summary>
    internal static SendResult Classify(HttpResponseMessage response, string body)
    {
        var status = (int)response.StatusCode;

        if (status == 429)
            return SendResult.Fail(NotificationFailureKind.Transient, "HTTP_429", "Zalo giới hạn tốc độ.", RetryAfterOf(response));
        if (status >= 500)
            return SendResult.Fail(NotificationFailureKind.Transient, "HTTP_" + status, "Zalo lỗi phía máy chủ.", RetryAfterOf(response));

        int? error = null;
        string? message = null;
        string? msgId = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.Number)
                error = e.GetInt32();
            if (root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                message = m.GetString();
            if (root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object
                && d.TryGetProperty("msg_id", out var id) && id.ValueKind == JsonValueKind.String)
                msgId = id.GetString();
        }
        catch (JsonException)
        {
            // Không phải JSON: xử lý theo HTTP status bên dưới.
        }

        if (error == 0)
            return SendResult.Ok(msgId, "0");

        if (error == null)
        {
            // 4xx không có mã lỗi Zalo: cấu hình/yêu cầu sai, thử lại không giúp ích.
            return status >= 400
                ? SendResult.Fail(NotificationFailureKind.Permanent, "HTTP_" + status, "Zalo từ chối yêu cầu.")
                : SendResult.Fail(NotificationFailureKind.Transient, "BAD_RESPONSE", "Phản hồi Zalo không đọc được.");
        }

        var code = error.Value.ToString();
        var safeMessage = Sanitize(message);
        var kind = error.Value switch
        {
            // SĐT không dùng Zalo / sai định dạng (cần kiểm chứng).
            -118 or -119 or -108 => NotificationFailureKind.InvalidRecipient,
            // Mẫu không tồn tại / chưa duyệt / sai tham số (cần kiểm chứng).
            -129 or -130 or -131 or -132 or -133 or -136 or -137 or -139 => NotificationFailureKind.TemplateRejected,
            // Hết hạn mức (cần kiểm chứng).
            -135 or -141 or -142 => NotificationFailureKind.QuotaExceeded,
            // Token sai/hết hạn: cần người dùng cấu hình lại.
            -124 or -216 => NotificationFailureKind.Permanent,
            // Còn lại: coi là tạm thời để thử lại, hết lượt sẽ chuyển kênh.
            _ => NotificationFailureKind.Transient
        };
        return SendResult.Fail(kind, code, safeMessage);
    }

    private static TimeSpan? RetryAfterOf(HttpResponseMessage response)
    {
        var ra = response.Headers.RetryAfter;
        if (ra?.Delta != null) return ra.Delta;
        if (ra?.Date != null)
        {
            var d = ra.Date.Value - DateTimeOffset.UtcNow;
            return d > TimeSpan.Zero ? d : null;
        }
        return null;
    }

    /// <summary>Lọc chuỗi giống SĐT khỏi thông điệp nhà cung cấp trước khi lưu.</summary>
    internal static string? Sanitize(string? text)
        => string.IsNullOrEmpty(text) ? text : PhoneLike.Replace(text, "***");

    private async Task<TenantNotificationSetting?> GetSettingAsync()
    {
        var query = await _settingRepository.GetQueryableAsync();
        return await _executer.FirstOrDefaultAsync(query);
    }
}
