using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Finance.BusinessLedger;

public interface IBusinessExpenseAppService : IApplicationService
{
    Task<PagedResultDto<BusinessExpenseDto>> GetListAsync(GetBusinessExpensesInput input);
    Task<BusinessExpenseDto> GetAsync(Guid id);
    Task<BusinessExpenseDto> CreateAsync(CreateUpdateBusinessExpenseDto input);
    Task<BusinessExpenseDto> UpdateAsync(Guid id, CreateUpdateBusinessExpenseDto input);
    Task DeleteAsync(Guid id);
}
