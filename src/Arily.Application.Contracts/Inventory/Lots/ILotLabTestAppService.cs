using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Inventory.Lots;

public interface ILotLabTestAppService : IApplicationService
{
    Task<ListResultDto<LotLabTestDto>> GetListAsync(Guid lotId);
    Task<LotLabTestDto> CreateAsync(Guid lotId, CreateUpdateLotLabTestDto input);
    Task<LotLabTestDto> UpdateAsync(Guid id, CreateUpdateLotLabTestDto input);
    Task DeleteAsync(Guid id);
}
