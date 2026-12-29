using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Disputes;

public interface IDisputeAppService : IApplicationService
{
    Task<DisputeDto> GetAsync(Guid id);
    Task<PagedResultDto<DisputeDto>> GetListAsync(GetDisputeListInput input);

    /// <summary>Thương lái nhận xử lý (người dùng hiện tại): Open/Reopened → InReview.</summary>
    Task<DisputeDto> AssignAsync(Guid id);

    Task<DisputeDto> ResolveAsync(Guid id, ResolveDisputeDto input);

    /// <summary>Thương lái tạo khiếu nại thay mặt nông dân (qua điện thoại).</summary>
    Task<DisputeDto> CreateOnBehalfAsync(CreateDisputeOnBehalfDto input);
}
