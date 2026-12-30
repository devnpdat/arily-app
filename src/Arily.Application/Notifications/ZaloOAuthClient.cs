using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

public enum ZaloTokenOutcome
{
    Success = 0,

    /// <summary>Zalo từ chối (code/refresh token sai, hết hạn, đã dùng): thử lại không giúp ích.</summary>
    Rejected = 1,

    /// <summary>Lỗi mạng, timeout, 429, 5xx: có thể thử lại, chưa kết luận token hỏng.</summary>
    Transient = 2
}

/// <summary>Kết quả gọi endpoint token. Không có ToString/log: chứa token.</summary>
public sealed class ZaloTokenResult
{
    public ZaloTokenOutcome Outcome { get; init; }
    public string? AccessToken { get; init; }
    public string? RefreshToken { get; init; }
    public int? ExpiresInSeconds { get; init; }
    public int? RefreshExpiresInSeconds { get; init; }

    public static ZaloTokenResult Failure(ZaloTokenOutcome outcome) => new() { Outcome = outcome };
}

/// <summary>Gọi endpoint token Zalo OA. Không log token, secret hay code.</summary>
public class ZaloOAuthClient : ITransientDependency
{
    private readonly IZnsHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ZaloOAuthClient> _logger;

    public ZaloOAuthClient(IZnsHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<ZaloOAuthClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public Task<ZaloTokenResult> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken ct = default)
        => PostAsync(new Dictionary<string, string>
        {
            [ZaloOAuthParams.Code] = code,
            [ZaloOAuthParams.GrantType] = ZaloOAuthParams.GrantAuthorizationCode,
            [ZaloOAuthParams.CodeVerifier] = codeVerifier
        }, ct);

    public Task<ZaloTokenResult> RefreshAsync(string refreshToken, CancellationToken ct = default)
        => PostAsync(new Dictionary<string, string>
        {
            [ZaloOAuthParams.RefreshToken] = refreshToken,
            [ZaloOAuthParams.GrantType] = ZaloOAuthParams.GrantRefreshToken
        }, ct);

    private async Task<ZaloTokenResult> PostAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        var options = ZaloOAuthOptions.From(_configuration);
        if (!options.IsConfigured)
            return ZaloTokenResult.Failure(ZaloTokenOutcome.Rejected);

        form[ZaloOAuthParams.AppId] = options.AppId!;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.TokenUrl)
            {
                Content = new FormUrlEncodedContent(form)
            };
            request.Headers.TryAddWithoutValidation(ZaloOAuthParams.SecretKeyHeader, options.SecretKey);

            using var client = _httpClientFactory.CreateClient();
            using var response = await client.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            var status = (int)response.StatusCode;
            if (status == 429 || status >= 500)
                return ZaloTokenResult.Failure(ZaloTokenOutcome.Transient);

            return Parse(text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ZaloTokenResult.Failure(ZaloTokenOutcome.Transient);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("ZaloOAuthClient: lỗi mạng {Type}", ex.GetType().Name);
            return ZaloTokenResult.Failure(ZaloTokenOutcome.Transient);
        }
    }

    /// <summary>Thành công khi có cả access_token và refresh_token (refresh token dùng 1 lần nên phải có bản mới).</summary>
    internal static ZaloTokenResult Parse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return ZaloTokenResult.Failure(ZaloTokenOutcome.Rejected);

            var access = StringOf(root, ZaloOAuthParams.RespAccessToken);
            var refresh = StringOf(root, ZaloOAuthParams.RespRefreshToken);
            if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh))
                return ZaloTokenResult.Failure(ZaloTokenOutcome.Rejected);

            return new ZaloTokenResult
            {
                Outcome = ZaloTokenOutcome.Success,
                AccessToken = access,
                RefreshToken = refresh,
                ExpiresInSeconds = SecondsOf(root, ZaloOAuthParams.RespExpiresIn),
                RefreshExpiresInSeconds = SecondsOf(root, ZaloOAuthParams.RespRefreshExpiresIn)
            };
        }
        catch (JsonException)
        {
            return ZaloTokenResult.Failure(ZaloTokenOutcome.Rejected);
        }
    }

    private static string? StringOf(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Zalo có thể trả expires_in là chuỗi hoặc số.</summary>
    private static int? SecondsOf(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var v))
            return null;
        var n = 0;
        var ok = v.ValueKind switch
        {
            JsonValueKind.Number => v.TryGetInt32(out n),
            JsonValueKind.String => int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n),
            _ => false
        };
        return ok && n > 0 ? n : null;
    }
}
