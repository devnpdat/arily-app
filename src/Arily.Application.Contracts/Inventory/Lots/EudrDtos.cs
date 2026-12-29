using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Inventory.Lots;

/// <summary>Một vấn đề khi kiểm tra sẵn sàng EUDR. Không chứa toạ độ hay thông tin nông dân.</summary>
public class EudrIssueDto
{
    /// <summary>Xem <see cref="EudrIssueCodes"/>.</summary>
    public string Code { get; set; } = null!;
    public EudrIssueSeverity Severity { get; set; }
    public string Message { get; set; } = null!;

    /// <summary>Vườn gây ra vấn đề; null với vấn đề cấp lô.</summary>
    public Guid? GardenId { get; set; }
}

public class EudrReadinessDto
{
    public Guid LotId { get; set; }
    public string LotCode { get; set; } = null!;
    public string? DestinationMarket { get; set; }

    /// <summary>true khi không còn vấn đề mức Blocker. Chỉ nói về độ đủ dữ liệu, không kết luận lô không phá rừng.</summary>
    public bool IsReady { get; set; }

    public EudrIssueDto[] Issues { get; set; } = Array.Empty<EudrIssueDto>();
}

/// <summary>Phân trang danh sách lô EU chưa sẵn sàng. MaxResultCount bị giới hạn tối đa 100 (xem <see cref="MaxPageSize"/>).</summary>
public class GetEudrNotReadyLotsInput : PagedResultRequestDto
{
    public const int MaxPageSize = 100;
}
