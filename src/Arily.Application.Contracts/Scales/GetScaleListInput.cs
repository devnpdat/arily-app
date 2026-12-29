using Volo.Abp.Application.Dtos;

namespace Arily.Scales;

public class GetScaleListInput : PagedAndSortedResultRequestDto
{
    /// <summary>Lọc theo trạng thái hoạt động; bỏ trống = tất cả.</summary>
    public bool? IsActive { get; set; }
}
