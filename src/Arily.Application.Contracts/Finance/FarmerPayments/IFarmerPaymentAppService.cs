using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Finance.FarmerPayments;

public interface IFarmerPaymentAppService : IApplicationService
{
    Task<FarmerPaymentDto> GetAsync(Guid id);
    Task<PagedResultDto<FarmerPaymentDto>> GetListAsync(GetFarmerPaymentListInput input);
    Task<FarmerPaymentDto> CreateAsync(CreateFarmerPaymentDto input);
    Task DeleteAsync(Guid id);
}
