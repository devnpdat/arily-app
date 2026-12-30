using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Arily.FarmerLinks;

public interface IFarmerAccessLinkAppService : IApplicationService
{
    Task<IssueFarmerAccessLinkResult> IssueAsync(Guid farmerId, IssueFarmerAccessLinkInput input);

    Task<List<FarmerAccessLinkDto>> GetListAsync(Guid farmerId);

    Task<FarmerAccessLinkDto> RevokeAsync(Guid id, RevokeFarmerAccessLinkInput input);
}

/// <summary>Tầng Application cho trang ẩn danh của nông dân. Controller chỉ render model.</summary>
public interface IFarmerPortalAppService : IApplicationService
{
    /// <param name="token">Secret trong URL. Không bao giờ ghi log.</param>
    /// <param name="cursor">Con trỏ trang kế, null = trang đầu.</param>
    /// <param name="ip">IP người xem, chỉ dùng để băm.</param>
    Task<FarmerPortalResult> ViewAsync(string? token, string? cursor, string? ip, string? userAgent, string? productQuery = null);

    /// <summary>Chi tiết phiếu cân. Phiếu không thuộc nông dân của token (hoặc khác tenant) → Status = NotFound.</summary>
    Task<FarmerTicketResult> GetTicketAsync(string? token, Guid ticketId, string? ip, string? userAgent);

    /// <summary>"Tôi đã xem phiếu". Idempotent: bấm lại vẫn chỉ có 1 bản ghi.</summary>
    Task<FarmerPortalActionResult> AcknowledgeTicketAsync(string? token, Guid ticketId, string? ip, string? userAgent);

    /// <summary>Tạo khiếu nại. Idempotent theo ClientRequestId; trùng đối tượng đang mở thì trả bản cũ; tối đa 5/ngày (giờ VN).</summary>
    Task<FarmerPortalActionResult> CreateDisputeAsync(string? token, CreateFarmerDisputeInput input, string? ip, string? userAgent);

    Task<FarmerDisputeResult> GetDisputeAsync(string? token, string? disputeNo, string? ip, string? userAgent);

    /// <summary>Phản hồi sau khi có kết quả. agree = false → mở lại nếu còn trong hạn.</summary>
    Task<FarmerPortalActionResult> SubmitFeedbackAsync(string? token, string? disputeNo, bool agree, string? ip, string? userAgent);

    /// <summary>P3-04: nông dân xác nhận giá hẹn. Giá hẹn của người khác → Status = NotFound. Đã Confirmed thì trả Ok + AlreadyExisted. Không còn ở trạng thái chờ / quá hạn → InvalidInput.</summary>
    Task<FarmerPortalActionResult> ConfirmPriceCommitmentAsync(string? token, Guid id, string? ip, string? userAgent);

    /// <summary>P3-04: nông dân từ chối giá hẹn, lý do tối đa 200 ký tự (tự cắt). Đã Rejected thì trả Ok + AlreadyExisted.</summary>
    Task<FarmerPortalActionResult> RejectPriceCommitmentAsync(string? token, Guid id, string? reason, string? ip, string? userAgent);

    /// <summary>P3-06: nông dân báo dự báo thu hoạch. Sản phẩm không dùng được / dữ liệu sai → InvalidInput; vườn của người khác → Status = NotFound; quá 20 dự báo Active → TooManyForecasts.</summary>
    Task<FarmerPortalActionResult> CreateHarvestForecastAsync(string? token, CreateFarmerHarvestForecastInput input, string? ip, string? userAgent);

    /// <summary>P3-06: nông dân huỷ dự báo của mình. Dự báo của người khác → Status = NotFound. Đã huỷ rồi → Ok + AlreadyExisted.</summary>
    Task<FarmerPortalActionResult> CancelHarvestForecastAsync(string? token, Guid id, string? ip, string? userAgent);

    /// <summary>P3-05: nhật ký canh tác của chính nông dân (keyset, 20 dòng/trang, mới nhất trước).</summary>
    Task<FarmerDiaryResult> GetDiaryAsync(string? token, string? cursor, string? ip, string? userAgent);

    /// <summary>P3-05: nông dân ghi nhật ký (kèm ảnh/ghi âm). Vườn của người khác → Status = NotFound. Quá 30 dòng/ngày → TooManyDiaryEntries.</summary>
    Task<FarmerPortalActionResult> CreateDiaryEntryAsync(string? token, CreateFarmerDiaryEntryInput input, string? ip, string? userAgent);

    /// <summary>P3-05: mở tệp đính kèm của chính nông dân. Tệp của người khác hoặc không có → Status = NotFound.</summary>
    Task<FarmerDiaryFileResult> OpenDiaryAttachmentAsync(string? token, Guid attachmentId, string? ip, string? userAgent);

    /// <summary>P3-07: trang chọn kỳ xuất sổ. Tính năng tắt (App:CreditStatement:Enabled) → Status = NotFound.</summary>
    Task<CreditStatementFormResult> GetCreditStatementFormAsync(string? token, string? ip, string? userAgent);

    /// <summary>P3-07: nông dân tự xuất bản sao sổ (3/6/12 tháng). Chưa tick đồng ý → ConsentRequired, không ghi gì. Tối đa 5 bản/ngày (giờ VN).</summary>
    Task<CreditStatementIssueResult> IssueCreditStatementAsync(string? token, int months, bool consent, string? ip, string? userAgent);
}
