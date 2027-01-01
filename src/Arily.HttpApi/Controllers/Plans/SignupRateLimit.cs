using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Arily.Controllers.Plans;

/// <summary>
/// Cấu hình rate limit cho POST api/app/signup (W-15): fixed window 1 phút theo IP, không hàng đợi.
/// Tách ra khỏi host module để test được. IP lấy từ RemoteIpAddress: sau proxy phải bật App:ForwardedHeaders (xem docs/ops/plans.md).
/// </summary>
public static class SignupRateLimit
{
    public const int DefaultPermitLimit = 5;

    public static int GetPermitLimit(IConfiguration configuration) =>
        int.TryParse(configuration["App:Signup:RateLimitPerMinute"], out var configured) && configured > 0
            ? configured
            : DefaultPermitLimit;

    public static RateLimitPartition<string> CreatePartition(HttpContext httpContext, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
}
