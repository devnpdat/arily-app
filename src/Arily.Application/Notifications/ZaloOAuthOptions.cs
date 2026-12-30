using System;
using Microsoft.Extensions.Configuration;

namespace Arily.Notifications;

/// <summary>
/// Cấu hình app Zalo cấp hệ thống (không theo tenant). SecretKey chỉ đọc từ cấu hình/biến môi trường
/// (App__ZaloOa__SecretKey), không có giá trị mặc định và không bao giờ được log.
/// </summary>
public sealed class ZaloOAuthOptions
{
    public const string AppIdKey = "App:ZaloOa:AppId";
    public const string SecretKeyKey = "App:ZaloOa:SecretKey";
    public const string RedirectUriKey = "App:ZaloOa:RedirectUri";
    public const string AuthorizeUrlKey = "App:ZaloOa:AuthorizeUrl";
    public const string TokenUrlKey = "App:ZaloOa:TokenUrl";

    // Mặc định theo nguồn thứ cấp trong docs/specs/W-07 (CHƯA đối chiếu tài liệu chính thức).
    public const string DefaultAuthorizeUrl = "https://oauth.zaloapp.com/v4/oa/permission";
    public const string DefaultTokenUrl = "https://oauth.zaloapp.com/v4/oa/access_token";

    public string? AppId { get; init; }
    public string? SecretKey { get; init; }
    public string? RedirectUri { get; init; }
    public string AuthorizeUrl { get; init; } = DefaultAuthorizeUrl;
    public string TokenUrl { get; init; } = DefaultTokenUrl;

    public bool IsConfigured
        => !string.IsNullOrWhiteSpace(AppId) && !string.IsNullOrWhiteSpace(SecretKey) && !string.IsNullOrWhiteSpace(RedirectUri);

    public static ZaloOAuthOptions From(IConfiguration configuration)
    {
        static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        return new ZaloOAuthOptions
        {
            AppId = Trim(configuration[AppIdKey]),
            SecretKey = Trim(configuration[SecretKeyKey]),
            RedirectUri = Trim(configuration[RedirectUriKey]),
            AuthorizeUrl = Trim(configuration[AuthorizeUrlKey]) ?? DefaultAuthorizeUrl,
            TokenUrl = Trim(configuration[TokenUrlKey]) ?? DefaultTokenUrl
        };
    }
}

/// <summary>Tên tham số/header của OAuth Zalo v4 gom một chỗ để đối chiếu và sửa theo tài liệu chính thức.</summary>
public static class ZaloOAuthParams
{
    public const string AppId = "app_id";
    public const string RedirectUri = "redirect_uri";
    public const string CodeChallenge = "code_challenge";
    public const string CodeChallengeMethod = "code_challenge_method";
    public const string CodeChallengeMethodValue = "S256";
    public const string State = "state";
    public const string Code = "code";
    public const string CodeVerifier = "code_verifier";
    public const string GrantType = "grant_type";
    public const string GrantAuthorizationCode = "authorization_code";
    public const string GrantRefreshToken = "refresh_token";
    public const string RefreshToken = "refresh_token";
    public const string SecretKeyHeader = "secret_key";

    public const string RespAccessToken = "access_token";
    public const string RespRefreshToken = "refresh_token";
    public const string RespExpiresIn = "expires_in";
    public const string RespRefreshExpiresIn = "refresh_token_expires_in";
}
