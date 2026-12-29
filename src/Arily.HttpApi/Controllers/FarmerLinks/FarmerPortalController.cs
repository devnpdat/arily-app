using System.Threading.Tasks;
using Arily.Enums;
using Arily.FarmerLinks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Volo.Abp.Auditing;

namespace Arily.Controllers.FarmerLinks;

/// <summary>
/// Trang công nợ ẩn danh cho nông dân. Không log token. Tắt audit để URL (chứa secret) không vào audit log.
/// </summary>
[ApiController]
[AllowAnonymous]
[DisableAuditing]
[EnableRateLimiting(PolicyName)]
public class FarmerPortalController : ArilyController
{
    public const string PolicyName = "farmer-portal";

    private readonly IFarmerPortalAppService _appService;

    public FarmerPortalController(IFarmerPortalAppService appService)
    {
        _appService = appService;
    }

    [HttpGet("/f/{token}")]
    public Task<IActionResult> ViewAsync(string token) => RenderAsync(token, null);

    [HttpGet("/f/{token}/more")]
    public Task<IActionResult> MoreAsync(string token, [FromQuery] string? cursor) => RenderAsync(token, cursor);

    private async Task<IActionResult> RenderAsync(string token, string? cursor)
    {
        SetSecurityHeaders();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();
        var result = await _appService.ViewAsync(token, cursor, ip, userAgent);

        switch (result.Status)
        {
            case FarmerLinkAccessResult.Ok:
                return Html(200, FarmerPortalHtmlRenderer.RenderLedger(result.Model!, token));
            case FarmerLinkAccessResult.Expired:
            case FarmerLinkAccessResult.Revoked:
                return Html(410, FarmerPortalHtmlRenderer.RenderMessage("Link đã hết hạn, hãy hỏi thương lái."));
            case FarmerLinkAccessResult.NoConsent:
                return Html(403, FarmerPortalHtmlRenderer.RenderMessage("Hiện không xem được sổ nợ này. Hãy hỏi thương lái."));
            default:
                return Html(404, FarmerPortalHtmlRenderer.RenderMessage("Link không đúng hoặc không còn dùng được."));
        }
    }

    private void SetSecurityHeaders()
    {
        var h = Response.Headers;
        h["Cache-Control"] = "no-store";
        h["Referrer-Policy"] = "no-referrer";
        h["X-Robots-Tag"] = "noindex";
        h["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'";
    }

    private static ContentResult Html(int status, string html) => new()
    {
        StatusCode = status,
        ContentType = "text/html; charset=utf-8",
        Content = html
    };
}
