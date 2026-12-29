using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Collection.PriceCommitments;

public interface IPriceCommitmentAppService : IApplicationService
{
    Task<PriceCommitmentDto> GetAsync(Guid id);
    Task<PagedResultDto<PriceCommitmentDto>> GetListAsync(GetPriceCommitmentListInput input);
    Task<PriceCommitmentDto> CreateAsync(CreatePriceCommitmentDto input);
    Task<PriceCommitmentDto> UpdateAsync(Guid id, UpdatePriceCommitmentDto input);
    Task DeleteAsync(Guid id);
    Task<PriceCommitmentDto> SendAsync(Guid id);
    Task<PriceCommitmentDto> CancelAsync(Guid id, CancelPriceCommitmentDto input);
}
