using System;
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

    [HttpGet("/f/{token}/tickets/{ticketId:guid}")]
    public async Task<IActionResult> TicketAsync(string token, Guid ticketId)
    {
        SetSecurityHeaders();
        var result = await _appService.GetTicketAsync(token, ticketId, Ip(), UserAgent());
        return result.Status == FarmerLinkAccessResult.Ok
            ? Html(200, FarmerPortalHtmlRenderer.RenderTicket(result.Ticket!, token))
            : Refused(result.Status);
    }

    // POST ẩn danh: không có cookie/phiên để CSRF lợi dụng, secret trong URL đóng vai trò chống CSRF
    // (kẻ tấn công không biết URL thì không gửi được form). Vì vậy bỏ antiforgery token.
    [HttpPost("/f/{token}/tickets/{ticketId:guid}/ack")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> AckAsync(string token, Guid ticketId)
    {
        SetSecurityHeaders();
        var result = await _appService.AcknowledgeTicketAsync(token, ticketId, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);
        return Html(200, FarmerPortalHtmlRenderer.RenderAckThanks(token));
    }

    // Secret trong URL đóng vai trò chống CSRF (xem ghi chú ở AckAsync).
    [HttpPost("/f/{token}/disputes")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> CreateDisputeAsync(string token, [FromForm] CreateFarmerDisputeInput input)
    {
        SetSecurityHeaders();
        var result = await _appService.CreateDisputeAsync(token, input, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);

        switch (result.Outcome)
        {
            case FarmerPortalOutcome.Ok:
                return SeeOther($"/f/{Uri.EscapeDataString(token)}/disputes/{Uri.EscapeDataString(result.DisputeNo!)}");
            case FarmerPortalOutcome.TooManyDisputes:
                return Html(429, FarmerPortalHtmlRenderer.RenderNotice(
                    "Hôm nay bác đã gửi nhiều khiếu nại rồi. Bác hãy gọi thương lái hoặc thử lại vào ngày mai.", token));
            default:
                return Html(400, FarmerPortalHtmlRenderer.RenderNotice(
                    "Chưa gửi được khiếu nại. Bác quay lại phiếu và thử lại.", token));
        }
    }

    [HttpGet("/f/{token}/disputes/{no}")]
    public async Task<IActionResult> DisputeAsync(string token, string no, [FromQuery] string? lienhe)
    {
        SetSecurityHeaders();
        var result = await _appService.GetDisputeAsync(token, no, Ip(), UserAgent());
        return result.Status == FarmerLinkAccessResult.Ok
            ? Html(200, FarmerPortalHtmlRenderer.RenderDispute(result.Dispute!, token, lienhe == "1"))
            : Refused(result.Status);
    }

    // Secret trong URL đóng vai trò chống CSRF (xem ghi chú ở AckAsync).
    [HttpPost("/f/{token}/disputes/{no}/feedback")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> FeedbackAsync(string token, string no, [FromForm] bool agree)
    {
        SetSecurityHeaders();
        var result = await _appService.SubmitFeedbackAsync(token, no, agree, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);

        var url = $"/f/{Uri.EscapeDataString(token)}/disputes/{Uri.EscapeDataString(no)}";
        if (result.Outcome == FarmerPortalOutcome.ReopenNotAllowed)
            url += "?lienhe=1";
        return SeeOther(url);
    }

    // P3-04. Secret trong URL đóng vai trò chống CSRF (xem ghi chú ở AckAsync). Rate limit: cùng nhóm "farmer-portal" + giới hạn POST theo link của host.
    [HttpPost("/f/{token}/price-commitments/{id:guid}/confirm")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> ConfirmPriceCommitmentAsync(string token, Guid id)
    {
        SetSecurityHeaders();
        var result = await _appService.ConfirmPriceCommitmentAsync(token, id, Ip(), UserAgent());
        return PriceCommitmentResponse(result, token, "Bác đã xác nhận giá hẹn.");
    }

    [HttpPost("/f/{token}/price-commitments/{id:guid}/reject")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> RejectPriceCommitmentAsync(string token, Guid id, [FromForm] string? reason)
    {
        SetSecurityHeaders();
        var result = await _appService.RejectPriceCommitmentAsync(token, id, reason, Ip(), UserAgent());
        return PriceCommitmentResponse(result, token, "Bác đã từ chối giá hẹn.");
    }

    // P3-06. Secret trong URL đóng vai trò chống CSRF (xem ghi chú ở AckAsync). Rate limit như các POST /f/ khác.
    [HttpPost("/f/{token}/harvest-forecasts")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> CreateHarvestForecastAsync(string token, [FromForm] CreateFarmerHarvestForecastInput input)
    {
        SetSecurityHeaders();
        var result = await _appService.CreateHarvestForecastAsync(token, input, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);

        switch (result.Outcome)
        {
            case FarmerPortalOutcome.Ok:
                return Html(200, FarmerPortalHtmlRenderer.RenderNotice("Đã ghi nhận lịch thu hoạch của bác.", token));
            case FarmerPortalOutcome.TooManyForecasts:
                return Html(429, FarmerPortalHtmlRenderer.RenderNotice(
                    "Bác đang có quá nhiều lịch thu hoạch. Bác hãy huỷ bớt lịch cũ rồi báo lại.", token));
            default:
                return Html(400, FarmerPortalHtmlRenderer.RenderNotice(
                    "Chưa ghi nhận được. Bác kiểm tra lại ngày thu hoạch, số kg và thử lại.", token));
        }
    }

    [HttpPost("/f/{token}/harvest-forecasts/{id:guid}/cancel")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> CancelHarvestForecastAsync(string token, Guid id)
    {
        SetSecurityHeaders();
        var result = await _appService.CancelHarvestForecastAsync(token, id, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);
        return result.Outcome == FarmerPortalOutcome.Ok
            ? Html(200, FarmerPortalHtmlRenderer.RenderNotice("Bác đã huỷ lịch thu hoạch này.", token))
            : Html(400, FarmerPortalHtmlRenderer.RenderNotice("Lịch này không huỷ được. Bác hãy hỏi thương lái.", token));
    }

    private IActionResult PriceCommitmentResponse(FarmerPortalActionResult result, string token, string okMessage)
    {
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);
        return result.Outcome == FarmerPortalOutcome.Ok
            ? Html(200, FarmerPortalHtmlRenderer.RenderNotice(okMessage, token))
            : Html(400, FarmerPortalHtmlRenderer.RenderNotice(
                "Giá hẹn này không còn xử lý được. Bác hãy hỏi thương lái.", token));
    }

    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();

    private string UserAgent() => Request.Headers.UserAgent.ToString();

    private IActionResult SeeOther(string url)
    {
        Response.StatusCode = 303;
        Response.Headers["Location"] = url;
        return new EmptyResult();
    }

    private IActionResult Refused(FarmerLinkAccessResult status)
    {
        switch (status)
        {
            case FarmerLinkAccessResult.Expired:
            case FarmerLinkAccessResult.Revoked:
                return Html(410, FarmerPortalHtmlRenderer.RenderMessage("Link đã hết hạn, hãy hỏi thương lái."));
            case FarmerLinkAccessResult.NoConsent:
                return Html(403, FarmerPortalHtmlRenderer.RenderMessage("Hiện không xem được sổ nợ này. Hãy hỏi thương lái."));
            default:
                return Html(404, FarmerPortalHtmlRenderer.RenderMessage("Link không đúng hoặc không còn dùng được."));
        }
    }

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
        // Middleware của host đã đặt sẵn; gán lại bằng indexer (cùng giá trị) nên không trùng header.
        FarmerPortalSecurityHeaders.Apply(Response.Headers);
    }

    private static ContentResult Html(int status, string html) => new()
    {
        StatusCode = status,
        ContentType = "text/html; charset=utf-8",
        Content = html
    };
}
