using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Finance.BusinessLedger;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

[RemoteService(IsEnabled = false)]
public class BusinessExpenseAppService : ArilyAppService, IBusinessExpenseAppService
{
    private readonly IRepository<BusinessExpense, Guid> _repository;

    public BusinessExpenseAppService(IRepository<BusinessExpense, Guid> repository)
    {
        _repository = repository;
    }

    public async Task<PagedResultDto<BusinessExpenseDto>> GetListAsync(GetBusinessExpensesInput input)
    {
        var query = (await _repository.GetQueryableAsync()).AsQueryable();
        if (input.From.HasValue)
        {
            var from = input.From.Value;
            query = query.Where(x => x.ExpenseDate >= from);
        }
        if (input.To.HasValue)
        {
            var to = input.To.Value;
            query = query.Where(x => x.ExpenseDate <= to);
        }
        if (input.Category.HasValue)
        {
            var category = input.Category.Value;
            query = query.Where(x => x.Category == category);
        }

        var total = await AsyncExecuter.CountAsync(query);
        var page = query.OrderByDescending(x => x.ExpenseDate).ThenByDescending(x => x.Id)
            .Skip(input.SkipCount).Take(input.MaxResultCount);
        var rows = await AsyncExecuter.ToListAsync(page);
        return new PagedResultDto<BusinessExpenseDto>(
            total, rows.Select(r => ObjectMapper.Map<BusinessExpense, BusinessExpenseDto>(r)).ToList());
    }

    public async Task<BusinessExpenseDto> GetAsync(Guid id)
        => ObjectMapper.Map<BusinessExpense, BusinessExpenseDto>(await GetOwnedAsync(id));

    public async Task<BusinessExpenseDto> CreateAsync(CreateUpdateBusinessExpenseDto input)
    {
        var entity = new BusinessExpense(GuidGenerator.Create(), CurrentTenant.Id,
            input.ExpenseDate, input.Category, input.Amount, input.Note, input.ReferenceNo);
        await _repository.InsertAsync(entity);
        return ObjectMapper.Map<BusinessExpense, BusinessExpenseDto>(entity);
    }

    public async Task<BusinessExpenseDto> UpdateAsync(Guid id, CreateUpdateBusinessExpenseDto input)
    {
        var entity = await GetOwnedAsync(id);
        entity.Update(input.ExpenseDate, input.Category, input.Amount, input.Note, input.ReferenceNo);
        await _repository.UpdateAsync(entity);
        return ObjectMapper.Map<BusinessExpense, BusinessExpenseDto>(entity);
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await GetOwnedAsync(id);
        await _repository.DeleteAsync(entity);
    }

    private async Task<BusinessExpense> GetOwnedAsync(Guid id)
    {
        var query = (await _repository.GetQueryableAsync()).Where(x => x.Id == id);
        var entity = await AsyncExecuter.FirstOrDefaultAsync(query);
        if (entity == null)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessExpenseNotFound);
        return entity;
    }
}
