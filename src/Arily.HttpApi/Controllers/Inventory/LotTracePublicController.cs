using System.Threading.Tasks;
using Arily.Inventory.LotTrace;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Volo.Abp.Auditing;

namespace Arily.Controllers.Inventory;

/// <summary>Trang truy xuất nguồn gốc công khai (P3-01). Không log token. Tắt audit để URL (chứa secret) không vào audit log.</summary>
[ApiController]
[AllowAnonymous]
[DisableAuditing]
[EnableRateLimiting(PolicyName)]
public class LotTracePublicController : ArilyController
{
    public const string PolicyName = "lot-trace";

    private readonly ILotTracePublicAppService _appService;

    public LotTracePublicController(ILotTracePublicAppService appService)
    {
        _appService = appService;
    }

    [HttpGet("/t/{token}")]
    public async Task<IActionResult> GetAsync(string token)
    {
        LotTraceSecurityHeaders.Apply(Response.Headers);
        var result = await _appService.GetAsync(token);
        // Token sai, đã thu hồi, lô bị xoá, tenant inactive: cùng một phản hồi 404.
        return result == null ? NotFound() : Ok(result);
    }
}

/// <summary>Header bảo mật cho mọi response dưới /t/ (kể cả 429 do rate limit); middleware của host gọi <see cref="Apply"/>.</summary>
public static class LotTraceSecurityHeaders
{
    public static bool AppliesTo(PathString path) => path.StartsWithSegments("/t");

    public static void Apply(IHeaderDictionary h)
    {
        h["Cache-Control"] = "no-store";
        h["Referrer-Policy"] = "no-referrer";
        h["X-Robots-Tag"] = "noindex, nofollow";
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
    }
}
