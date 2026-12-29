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
    Task<FarmerPortalResult> ViewAsync(string? token, string? cursor, string? ip, string? userAgent);
}
