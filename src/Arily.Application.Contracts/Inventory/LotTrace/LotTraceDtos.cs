using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Arily.Inventory.LotTrace;

/// <summary>Kết quả tạo link truy xuất. Token và Url chỉ xuất hiện một lần ở đây, DB chỉ giữ hash.</summary>
public class CreateLotTraceLinkResult
{
    public Guid LinkId { get; set; }
    public Guid LotId { get; set; }
    public string Token { get; set; } = null!;
    public string Url { get; set; } = null!;
}

/// <summary>Vùng trồng mức tỉnh/huyện. Không có địa chỉ chi tiết hay toạ độ.</summary>
public class PublicLotTraceRegionDto
{
    public string? ProvinceCode { get; set; }
    public string? DistrictCode { get; set; }
}

/// <summary>
/// Dữ liệu công khai của trang truy xuất. Cố ý KHÔNG có tên nông dân, SĐT, CCCD, địa chỉ, toạ độ, tên vườn, giá.
/// Thêm trường mới vào đây phải qua review quyền riêng tư.
/// </summary>
public class PublicLotTraceDto
{
    public string ProductName { get; set; } = null!;

    /// <summary>Ngày nhận lô theo giờ Việt Nam (chỉ ngày).</summary>
    public DateOnly ReceivedDate { get; set; }

    /// <summary>null nếu nông dân chưa đồng ý (consent Traceability) hoặc lô không có thông tin vùng.</summary>
    public PublicLotTraceRegionDto? Region { get; set; }

    /// <summary>null nếu chưa có consent hoặc lô không gắn vườn.</summary>
    public decimal? GardenAreaHectare { get; set; }

    /// <summary>"measured" (đo từ ranh giới) hoặc "declared" (kê khai); null khi GardenAreaHectare null.</summary>
    public string? GardenAreaSource { get; set; }

    public bool HasBoundary { get; set; }
    public string TraderName { get; set; } = null!;
    public string LotCode { get; set; } = null!;
}

public interface ILotTraceAppService : IApplicationService
{
    /// <summary>Tạo link mới cho lô; link Active cũ (nếu có) bị thu hồi.</summary>
    Task<CreateLotTraceLinkResult> CreateAsync(Guid lotId);

    /// <summary>Thu hồi link Active của lô. Không có link Active: LotTraceLinkNotFound.</summary>
    Task RevokeAsync(Guid lotId);
}

/// <summary>Tầng Application cho trang ẩn danh /t/{token}. Trả null cho mọi trường hợp không xem được (404 giống nhau).</summary>
public interface ILotTracePublicAppService : IApplicationService
{
    /// <param name="token">Secret trong URL. Không bao giờ ghi log.</param>
    Task<PublicLotTraceDto?> GetAsync(string? token);
}
