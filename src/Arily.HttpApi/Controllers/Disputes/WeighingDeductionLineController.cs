using System;
using System.Threading.Tasks;
using Arily.Disputes;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Disputes;

[ApiController]
[Route("api/app/weighing-deduction-lines")]
[Authorize(ArilyPermissions.Disputes.Default)]
public class WeighingDeductionLineController : ArilyController
{
    private readonly IWeighingDeductionLineAppService _service;
    private readonly ILogger<WeighingDeductionLineController> _logger;

    public WeighingDeductionLineController(
        IWeighingDeductionLineAppService service,
        ILogger<WeighingDeductionLineController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet("reasons")]
    [Authorize(ArilyPermissions.Disputes.Default)]
    public async Task<ListResultDto<DeductionReasonDto>> GetReasonsAsync()
    {
        return await _service.GetReasonsAsync();
    }

    [HttpGet]
    [Authorize(ArilyPermissions.Disputes.Default)]
    public async Task<ListResultDto<WeighingDeductionLineDto>> GetListAsync([FromQuery] Guid weighingTicketId)
    {
        _logger.LogInformation("GetDeductionLines: ticketId={TicketId}", weighingTicketId);
        return await _service.GetListAsync(weighingTicketId);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.Disputes.Manage)]
    public async Task<WeighingDeductionLineDto> CreateAsync([FromBody] CreateWeighingDeductionLineDto input)
    {
        _logger.LogInformation("CreateDeductionLine: ticketId={TicketId} reasonId={ReasonId}", input.WeighingTicketId, input.ReasonId);
        return await _service.CreateAsync(input);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.Disputes.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteDeductionLine: id={Id}", id);
        await _service.DeleteAsync(id);
    }
}
