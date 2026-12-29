using System;
using System.Threading.Tasks;
using Arily.Finance.BusinessLedger;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Finance;

[ApiController]
[Route("api/app/business-expenses")]
[Authorize(ArilyPermissions.BusinessLedger.Default)]
public class BusinessExpenseController : ArilyController
{
    private readonly IBusinessExpenseAppService _service;
    private readonly ILogger<BusinessExpenseController> _logger;

    public BusinessExpenseController(IBusinessExpenseAppService service, ILogger<BusinessExpenseController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet]
    public async Task<PagedResultDto<BusinessExpenseDto>> GetListAsync([FromQuery] GetBusinessExpensesInput input)
    {
        _logger.LogInformation("GetBusinessExpenses: from={From} to={To} category={Category}", input.From, input.To, input.Category);
        return await _service.GetListAsync(input);
    }

    [HttpGet("{id:guid}")]
    public async Task<BusinessExpenseDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetBusinessExpense: id={Id}", id);
        return await _service.GetAsync(id);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.BusinessLedger.ManageExpenses)]
    public async Task<BusinessExpenseDto> CreateAsync([FromBody] CreateUpdateBusinessExpenseDto input)
    {
        _logger.LogInformation("CreateBusinessExpense: date={Date} category={Category}", input.ExpenseDate, input.Category);
        return await _service.CreateAsync(input);
    }

    [HttpPut("{id:guid}")]
    [Authorize(ArilyPermissions.BusinessLedger.ManageExpenses)]
    public async Task<BusinessExpenseDto> UpdateAsync(Guid id, [FromBody] CreateUpdateBusinessExpenseDto input)
    {
        _logger.LogInformation("UpdateBusinessExpense: id={Id}", id);
        return await _service.UpdateAsync(id, input);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.BusinessLedger.ManageExpenses)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteBusinessExpense: id={Id}", id);
        await _service.DeleteAsync(id);
    }
}
