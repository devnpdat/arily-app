using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.FarmerLinks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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

    private readonly ICreditStatementAppService _verifyService;

    public FarmerPortalController(IFarmerPortalAppService appService, ICreditStatementAppService verifyService)
    {
        _appService = appService;
        _verifyService = verifyService;
    }

    [HttpGet("/f/{token}")]
    public Task<IActionResult> ViewAsync(string token, [FromQuery] string? q) => RenderAsync(token, null, q);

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

    // P3-05: nhật ký canh tác.
    [HttpGet("/f/{token}/diary")]
    public async Task<IActionResult> DiaryAsync(string token, [FromQuery] string? cursor)
    {
        SetSecurityHeaders();
        var result = await _appService.GetDiaryAsync(token, cursor, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        return Html(200, FarmerPortalHtmlRenderer.RenderDiary(result, token, todayVn));
    }

    // Secret trong URL đóng vai trò chống CSRF (xem ghi chú ở AckAsync). Tổng body tối đa 18 MB (3 ảnh x 5 MB + 1 ghi âm x 3 MB).
    [HttpPost("/f/{token}/diary")]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(DiaryRequestMaxBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = DiaryRequestMaxBytes, ValueCountLimit = 32, MultipartHeadersLengthLimit = 8192)]
    public async Task<IActionResult> CreateDiaryEntryAsync(
        string token,
        [FromForm] FarmingDiaryEventType eventType,
        [FromForm] DateOnly performedOn,
        [FromForm] Guid? gardenId,
        [FromForm] string? inputName,
        [FromForm] string? dosage,
        [FromForm] string? note,
        [FromForm] IFormFileCollection? photos,
        [FromForm] IFormFile? voice)
    {
        SetSecurityHeaders();

        var input = new CreateFarmerDiaryEntryInput
        {
            EventType = eventType,
            PerformedOn = performedOn,
            GardenId = gardenId,
            InputName = inputName,
            Dosage = dosage,
            Note = note
        };

        var photoFiles = photos?.Where(f => f.Length > 0).ToList() ?? new List<IFormFile>();
        var voiceFile = voice is { Length: > 0 } ? voice : null;

        // Kiểm số lượng/kích thước trước khi đọc vào bộ nhớ.
        if (photoFiles.Count > 3)
            return DiaryNotice(FarmerPortalOutcome.DiaryTooManyFiles, token);
        if (photoFiles.Any(f => f.Length > 5L * 1024 * 1024) || (voiceFile?.Length ?? 0) > 3L * 1024 * 1024)
            return DiaryNotice(FarmerPortalOutcome.DiaryFileTooLarge, token);

        foreach (var f in photoFiles)
            input.Uploads.Add(new FarmerDiaryUploadInput { Kind = FarmingDiaryAttachmentKind.Photo, Content = await ReadAllAsync(f) });
        if (voiceFile != null)
            input.Uploads.Add(new FarmerDiaryUploadInput { Kind = FarmingDiaryAttachmentKind.Voice, Content = await ReadAllAsync(voiceFile) });

        var result = await _appService.CreateDiaryEntryAsync(token, input, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);
        return result.Outcome == FarmerPortalOutcome.Ok
            ? SeeOther($"/f/{Uri.EscapeDataString(token)}/diary")
            : DiaryNotice(result.Outcome, token);
    }

    [HttpGet("/f/{token}/diary/files/{attachmentId:guid}")]
    public async Task<IActionResult> DiaryFileAsync(string token, Guid attachmentId)
    {
        SetSecurityHeaders();
        var result = await _appService.OpenDiaryAttachmentAsync(token, attachmentId, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok || result.Content == null)
            return Refused(result.Status);

        // Content-Type lấy từ nhận dạng magic bytes lúc lưu, không từ tên/Content-Type người gửi. nosniff đã đặt ở SetSecurityHeaders.
        Response.Headers["Content-Disposition"] = "inline";
        return File(result.Content, result.ContentType ?? "application/octet-stream", enableRangeProcessing: true);
    }

    // P3-07: nông dân tự xuất bản sao sổ giao dịch. Công tắc App:CreditStatement:Enabled tắt → 404.
    [HttpGet("/f/{token}/statement")]
    public async Task<IActionResult> StatementFormAsync(string token)
    {
        SetSecurityHeaders();
        var result = await _appService.GetCreditStatementFormAsync(token, Ip(), UserAgent());
        return result.Status == FarmerLinkAccessResult.Ok
            ? Html(200, CreditStatementHtmlRenderer.RenderForm(token))
            : Refused(result.Status);
    }

    // Secret trong URL đóng vai trò chống CSRF (xem ghi chú ở AckAsync).
    [HttpPost("/f/{token}/statement")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> StatementIssueAsync(string token, [FromForm] int months, [FromForm] bool consent)
    {
        SetSecurityHeaders();
        var result = await _appService.IssueCreditStatementAsync(token, months, consent, Ip(), UserAgent());
        if (result.Status != FarmerLinkAccessResult.Ok)
            return Refused(result.Status);

        switch (result.Outcome)
        {
            case CreditStatementIssueOutcome.Ok:
                return Html(200, CreditStatementHtmlRenderer.RenderStatement(result.Model!));
            case CreditStatementIssueOutcome.ConsentRequired:
                return Html(400, CreditStatementHtmlRenderer.RenderNotice(
                    "Bác cần đánh dấu ô đồng ý trước khi xuất sổ.", token));
            case CreditStatementIssueOutcome.TooManyPerDay:
                return Html(429, CreditStatementHtmlRenderer.RenderNotice(
                    "Hôm nay bác đã xuất 5 bản rồi. Bác xuất tiếp vào ngày mai nhé.", token));
            default:
                return Html(400, CreditStatementHtmlRenderer.RenderNotice(
                    "Kỳ xuất sổ chỉ được chọn 3, 6 hoặc 12 tháng.", token));
        }
    }

    // P3-07: xác minh công khai. Không trả SĐT, không trả tên đầy đủ. Cùng rate limit "farmer-portal".
    [HttpGet("/verify/statement")]
    public async Task<IActionResult> VerifyStatementAsync([FromQuery(Name = "ref")] string? referenceNo, [FromQuery] string? code)
    {
        SetSecurityHeaders();
        var result = await _verifyService.VerifyAsync(referenceNo, code);
        return Html(200, CreditStatementHtmlRenderer.RenderVerify(result));
    }

    private const long DiaryRequestMaxBytes = 18L * 1024 * 1024 + 64 * 1024;

    private static async Task<byte[]> ReadAllAsync(IFormFile file)
    {
        using var ms = new System.IO.MemoryStream((int)file.Length);
        await using var s = file.OpenReadStream();
        await s.CopyToAsync(ms);
        return ms.ToArray();
    }

    private IActionResult DiaryNotice(FarmerPortalOutcome outcome, string token)
    {
        var (status, message) = outcome switch
        {
            FarmerPortalOutcome.TooManyDiaryEntries => (429, "Hôm nay bác đã ghi nhiều rồi. Bác ghi tiếp vào ngày mai nhé."),
            FarmerPortalOutcome.DiaryTooManyFiles => (400, "Mỗi lần ghi tối đa 3 ảnh và 1 file ghi âm."),
            FarmerPortalOutcome.DiaryFileTooLarge => (400, "Ảnh quá lớn, tối đa 5 MB. Ghi âm tối đa 3 MB."),
            FarmerPortalOutcome.DiaryFileInvalid => (400, "File không đúng loại. Bác chọn ảnh JPG, PNG, WebP hoặc file ghi âm."),
            _ => (400, "Chưa ghi được nhật ký. Bác kiểm tra ngày làm (không quá hôm nay, không quá 1 năm trước) rồi thử lại.")
        };
        return Html(status, FarmerPortalHtmlRenderer.RenderNotice(message, token));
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

    private async Task<IActionResult> RenderAsync(string token, string? cursor, string? productQuery = null)
    {
        SetSecurityHeaders();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();
        var result = await _appService.ViewAsync(token, cursor, ip, userAgent, productQuery);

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
