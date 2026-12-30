using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

/// <summary>
/// Gửi SMS brandname (CSKH) qua eSMS.vn. KHÔNG ném lỗi: mọi kết quả trả qua <see cref="SendResult"/>.
/// ApiKey, SecretKey, SĐT và nội dung tin không bao giờ vào log (chỉ log SMSID và CodeResult).
/// Tài liệu đã đọc (do trưởng nhóm tóm tắt):
///   https://developers.esms.vn/esms-api/ham-gui-tin/tin-nhan-sms-otp-cskh.md
///   https://developers.esms.vn/esms-api/bang-ma-loi.md
/// Cấu hình hệ thống (IConfiguration): App:Sms:Provider ("esms", rỗng = không khả dụng),
/// App:Sms:Esms:ApiKey, SecretKey (lấy từ biến môi trường, không đưa vào appsettings), Brandname,
/// Sandbox (mặc định true khi môi trường Development), BaseUrl (tuỳ chọn, mặc định endpoint eSMS).
/// </summary>
[ExposeServices(typeof(INotificationSender), typeof(SmsBrandnameSender))]
public class SmsBrandnameSender : INotificationSender, ITransientDependency
{
    public const string ProviderKey = "App:Sms:Provider";
    public const string ProviderEsms = "esms";
    public const string ApiKeyKey = "App:Sms:Esms:ApiKey";
    public const string SecretKeyKey = "App:Sms:Esms:SecretKey";
    public const string BrandnameKey = "App:Sms:Esms:Brandname";
    public const string SandboxKey = "App:Sms:Esms:Sandbox";
    public const string BaseUrlKey = "App:Sms:Esms:BaseUrl";
    public const string DefaultEndpoint = "https://rest.esms.vn/MainService.svc/json/SendMultipleMessage_V4_post_json/";

    /// <summary>Loại tin CSKH theo tài liệu eSMS.</summary>
    private const string SmsTypeCskh = "2";

    private readonly IZnsHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IAbpHostEnvironment _environment;
    private readonly ILogger<SmsBrandnameSender> _logger;

    public SmsBrandnameSender(
        IZnsHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IAbpHostEnvironment environment,
        ILogger<SmsBrandnameSender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public NotificationChannel Channel => NotificationChannel.SmsBrandname;

    public Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default)
        => Task.FromResult(IsConfigured());

    private bool IsConfigured()
        => string.Equals(_configuration[ProviderKey]?.Trim(), ProviderEsms, StringComparison.OrdinalIgnoreCase)
           && !string.IsNullOrWhiteSpace(_configuration[ApiKeyKey])
           && !string.IsNullOrWhiteSpace(_configuration[SecretKeyKey])
           && !string.IsNullOrWhiteSpace(_configuration[BrandnameKey]);

    private bool IsSandbox()
        => bool.TryParse(_configuration[SandboxKey], out var b) ? b : _environment.IsDevelopment();

    public async Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default)
    {
        try
        {
            if (!IsConfigured())
                return SendResult.Fail(NotificationFailureKind.Permanent, "NOT_CONFIGURED", "Chưa cấu hình SMS brandname.");

            var content = BuildContent(message.TemplateCode, message.Params);
            if (content == null)
                return SendResult.Fail(NotificationFailureKind.TemplateRejected, "NO_SMS_TEMPLATE", "Chưa có mẫu SMS cho loại tin này.");

            var body = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["ApiKey"] = _configuration[ApiKeyKey]!.Trim(),
                ["SecretKey"] = _configuration[SecretKeyKey]!.Trim(),
                ["Phone"] = PhoneNumberNormalizer.ToDigitsOnly(message.RecipientE164),
                ["Content"] = content,
                ["Brandname"] = _configuration[BrandnameKey]!.Trim(),
                ["SmsType"] = SmsTypeCskh,
                ["IsUnicode"] = IsAscii(content) ? "0" : "1",
                ["Sandbox"] = IsSandbox() ? "1" : "0",
                // eSMS chặn RequestId trùng trong 24h (mã 124) và giới hạn 50 ký tự: dùng OutboxId (32 ký tự) làm khoá idempotency.
                ["RequestId"] = message.OutboxId.ToString("N")
            });

            var endpoint = string.IsNullOrWhiteSpace(_configuration[BaseUrlKey]) ? DefaultEndpoint : _configuration[BaseUrlKey]!.Trim();
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };

            using var client = _httpClientFactory.CreateClient();
            using var response = await client.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            var result = Classify(response, text);

            if (result.ProviderCode == "103")
                _logger.LogWarning("SmsBrandnameSender: eSMS báo hết số dư (CodeResult=103), cần nạp tiền");
            else
                _logger.LogInformation("SmsBrandnameSender: CodeResult={Code} SMSID={SmsId}", result.ProviderCode, result.ProviderMessageId);
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // HttpClient.Timeout.
            return SendResult.Fail(NotificationFailureKind.Transient, "TIMEOUT", "Hết thời gian chờ eSMS.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("SmsBrandnameSender: lỗi mạng {Type}", ex.GetType().Name);
            return SendResult.Fail(NotificationFailureKind.Transient, "NETWORK", "Lỗi kết nối tới eSMS.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError("SmsBrandnameSender: lỗi không mong đợi {Type}", ex.GetType().Name);
            return SendResult.Fail(NotificationFailureKind.Transient, "UNEXPECTED", "Lỗi không xác định khi gọi eSMS.");
        }
    }

    /// <summary>
    /// Phân loại phản hồi theo bảng mã lỗi eSMS (https://developers.esms.vn/esms-api/bang-ma-loi.md).
    /// 100 = eSMS đã nhận (chưa phải đã tới máy). 124 = RequestId trùng → coi như đã gửi.
    /// </summary>
    internal static SendResult Classify(HttpResponseMessage response, string body)
    {
        var status = (int)response.StatusCode;
        if (status == 429)
            return SendResult.Fail(NotificationFailureKind.Transient, "HTTP_429", "eSMS giới hạn tốc độ.");
        if (status >= 500)
            return SendResult.Fail(NotificationFailureKind.Transient, "HTTP_" + status, "eSMS lỗi phía máy chủ.");

        string? code = null;
        string? smsId = null;
        string? error = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            code = ReadString(root, "CodeResult");
            smsId = ReadString(root, "SMSID");
            error = ReadString(root, "ErrorMessage");
        }
        catch (JsonException)
        {
            // Không phải JSON: xử lý theo HTTP status bên dưới.
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return status >= 400
                ? SendResult.Fail(NotificationFailureKind.Permanent, "HTTP_" + status, "eSMS từ chối yêu cầu.")
                : SendResult.Fail(NotificationFailureKind.Transient, "BAD_RESPONSE", "Phản hồi eSMS không đọc được.");
        }

        code = code.Trim();
        switch (code)
        {
            case "100":
                return SendResult.Ok(smsId, code);
            case "124":
                // RequestId đã được eSMS nhận trong 24h qua: lần gửi trước đã thành công.
                return SendResult.Ok(string.IsNullOrWhiteSpace(smsId) ? null : smsId, code);
        }

        var safeMessage = ZaloZnsSender.Sanitize(error);
        var kind = code switch
        {
            // 103 hết số dư: thử lại sau khi nạp tiền (sender ghi cảnh báo).
            "103" => NotificationFailureKind.Transient,
            // 99 số bị chặn, 108 số sai định dạng.
            "99" or "108" => NotificationFailureKind.InvalidRecipient,
            // 118 loại tin không hỗ trợ, 146 sai template CSKH, 201 từ khoá bị chặn, 300 thiếu loại tin.
            "118" or "146" or "201" or "300" => NotificationFailureKind.TemplateRejected,
            // 101 sai key, 102 không bảng giá, 104 brandname chưa kích hoạt, 140 IP chưa whitelist,
            // 143 tài khoản khoá, 177 nhà mạng chưa đăng ký; mã khác: vĩnh viễn kèm mã trong lỗi.
            _ => NotificationFailureKind.Permanent
        };
        return SendResult.Fail(kind, code, safeMessage);
    }

    private static string? ReadString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var p)) return null;
        return p.ValueKind switch
        {
            JsonValueKind.String => p.GetString(),
            JsonValueKind.Number => p.GetRawText(),
            _ => null
        };
    }

    private static bool IsAscii(string s) => s.All(c => c < 128);

    /// <summary>
    /// Dựng nội dung SMS từ tham số của outbox (cùng bộ tham số với ZNS). Trả null nếu loại tin chưa có mẫu.
    /// Với SmsType=2 (CSKH) nội dung phải khớp mẫu đã đăng ký với eSMS (lỗi 146): các câu dưới đây là bản đề xuất, cần đăng ký.
    /// </summary>
    internal static string? BuildContent(string templateCode, IReadOnlyDictionary<string, string> p)
    {
        string V(string key) => p.TryGetValue(key, out var v) ? v?.Trim() ?? string.Empty : string.Empty;
        string WithLink(string text) => V("link").Length == 0 ? text : $"{text} Xem: {V("link")}";

        switch (templateCode)
        {
            case NotificationOutbox.TemplateWeighingTicketV1:
                return WithLink($"{V("trader_name")}: Phiếu cân {V("ticket_no")} {V("product_name")} {V("payable_kg")}, " +
                                $"đơn giá {V("unit_price")}, thành tiền {V("total_amount")} lúc {V("weighed_at")}.");
            case NotificationOutbox.TemplateDebtLinkV1:
                return $"Thương lái {V("trader_name")} gửi bác link xem công nợ: {V("link")}. Link hết hạn {V("expire_date")}.";
            case NotificationOutbox.TemplateDisputeResultV1:
            {
                var amount = V("adjust_amount").Length == 0 ? string.Empty : $", số tiền {V("adjust_amount")}";
                var reason = V("reason").Length == 0 ? string.Empty : $" Lý do: {V("reason")}.";
                return $"{V("trader_name")}: khiếu nại {V("dispute_no")} đã xử lý: {V("result")}{amount}.{reason}";
            }
            case NotificationOutbox.TemplatePriceAlertV1:
            {
                var grade = V("grade").Length == 0 ? string.Empty : " " + V("grade");
                return $"{V("trader_name")}: giá {V("product_name")}{grade} ngày {V("effective_date")} là {V("price")}.";
            }
            case NotificationOutbox.TemplatePriceCommitmentSentV1:
                return WithLink($"Giá hẹn {V("commitment_no")}: {V("product_name")} {V("price")}, thu hoạch {V("harvest_range")}.");
            case NotificationOutbox.TemplatePriceCommitmentCancelledV1:
            {
                var reason = V("reason").Length == 0 ? string.Empty : $" Lý do: {V("reason")}.";
                return $"Giá hẹn {V("commitment_no")} đã bị huỷ.{reason}";
            }
            default:
                return null;
        }
    }
}
