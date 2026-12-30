using Microsoft.AspNetCore.Http;

namespace Arily.Controllers.FarmerLinks;

/// <summary>
/// Header bảo mật cho mọi response dưới /f/ (kể cả 400 do bind lỗi và 429 do rate limit).
/// Middleware của host gọi <see cref="Apply"/> trước UseRateLimiter; gán bằng indexer nên gọi lại không bị trùng header.
/// </summary>
public static class FarmerPortalSecurityHeaders
{
    public const string PathPrefix = "/f/";

    public const string ContentSecurityPolicy =
        "default-src 'none'; style-src 'unsafe-inline'; img-src 'self'; media-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

    public static bool AppliesTo(PathString path) => path.StartsWithSegments("/f");

    public static void Apply(IHeaderDictionary h)
    {
        h["Cache-Control"] = "no-store";
        h["Referrer-Policy"] = "no-referrer";
        h["X-Robots-Tag"] = "noindex, nofollow";
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Content-Security-Policy"] = ContentSecurityPolicy;
    }
}
