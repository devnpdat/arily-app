using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Arily.FarmerLinks;

/// <summary>P3-07: xác minh công khai và quản lý (thu hồi) bản sao sổ giao dịch. Nhân viên KHÔNG có API xuất sổ thay nông dân.</summary>
public interface ICreditStatementAppService : IApplicationService
{
    /// <summary>Công khai, không cần đăng nhập. Chỉ trả trạng thái, tên thương lái, kỳ, tổng tiền hàng, số dư cuối kỳ và tên che. Mã sai hoặc số tham chiếu không có → Invalid.</summary>
    Task<CreditStatementVerifyResult> VerifyAsync(string? referenceNo, string? code);

    /// <summary>Danh sách bản đã xuất của một nông dân, mới nhất trước.</summary>
    Task<List<CreditStatementIssueDto>> GetListAsync(Guid farmerId);

    /// <summary>Thu hồi kèm lý do. Đã thu hồi → lỗi AlreadyRevoked.</summary>
    Task<CreditStatementIssueDto> RevokeAsync(Guid id, RevokeCreditStatementInput input);
}
