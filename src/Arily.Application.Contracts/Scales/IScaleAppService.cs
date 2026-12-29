using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Scales;

public interface IScaleAppService : IApplicationService
{
    Task<ScaleDto> GetAsync(Guid id);
    Task<PagedResultDto<ScaleDto>> GetListAsync(GetScaleListInput input);
    Task<ScaleDto> CreateAsync(CreateScaleDto input);
    Task<ScaleDto> UpdateAsync(Guid id, UpdateScaleDto input);
    Task<ScaleDto> DeactivateAsync(Guid id);
}
