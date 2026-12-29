using System;
using System.Threading.Tasks;
using Arily.Disputes;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Disputes;

/// <summary>Khiếu nại phía thương lái. Không log nội dung ghi chú.</summary>
[ApiController]
[Route("api/app/disputes")]
[Authorize(ArilyPermissions.Disputes.Default)]
public class DisputeController : ArilyController
{
    private readonly IDisputeAppService _disputeAppService;
    private readonly ILogger<DisputeController> _logger;

    public DisputeController(IDisputeAppService disputeAppService, ILogger<DisputeController> logger)
    {
        _disputeAppService = disputeAppService;
        _logger = logger;
    }

    [HttpGet("{id:guid}")]
    [Authorize(ArilyPermissions.Disputes.Default)]
    public async Task<DisputeDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetDispute: id={Id}", id);
        return await _disputeAppService.GetAsync(id);
    }

    [HttpGet]
    [Authorize(ArilyPermissions.Disputes.Default)]
    public async Task<PagedResultDto<DisputeDto>> GetListAsync([FromQuery] GetDisputeListInput input)
    {
        _logger.LogInformation("GetDisputeList: status={Status} overdue={Overdue}", input.Status, input.IsOverdue);
        return await _disputeAppService.GetListAsync(input);
    }

    [HttpPost("{id:guid}/assign")]
    [Authorize(ArilyPermissions.Disputes.Manage)]
    public async Task<DisputeDto> AssignAsync(Guid id)
    {
        _logger.LogInformation("AssignDispute: id={Id}", id);
        return await _disputeAppService.AssignAsync(id);
    }

    [HttpPost("{id:guid}/resolve")]
    [Authorize(ArilyPermissions.Disputes.Manage)]
    public async Task<DisputeDto> ResolveAsync(Guid id, [FromBody] ResolveDisputeDto input)
    {
        _logger.LogInformation("ResolveDispute: id={Id} outcome={Outcome}", id, input.Outcome);
        return await _disputeAppService.ResolveAsync(id, input);
    }

    [HttpPost("on-behalf")]
    [Authorize(ArilyPermissions.Disputes.Manage)]
    public async Task<DisputeDto> CreateOnBehalfAsync([FromBody] CreateDisputeOnBehalfDto input)
    {
        _logger.LogInformation("CreateDisputeOnBehalf: farmerId={FarmerId} subjectId={SubjectId}", input.FarmerId, input.SubjectId);
        return await _disputeAppService.CreateOnBehalfAsync(input);
    }
}
