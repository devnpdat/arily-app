using System;
using System.Threading.Tasks;
using Arily.Collection.PriceCommitments;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Collection;

[ApiController]
[Route("api/app/price-commitments")]
[Authorize(ArilyPermissions.PriceCommitments.Default)]
public class PriceCommitmentController : ArilyController
{
    private readonly IPriceCommitmentAppService _appService;
    private readonly ILogger<PriceCommitmentController> _logger;

    public PriceCommitmentController(IPriceCommitmentAppService appService, ILogger<PriceCommitmentController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet("{id:guid}")]
    public Task<PriceCommitmentDto> GetAsync(Guid id) => _appService.GetAsync(id);

    [HttpGet]
    public Task<PagedResultDto<PriceCommitmentDto>> GetListAsync([FromQuery] GetPriceCommitmentListInput input)
        => _appService.GetListAsync(input);

    [HttpPost]
    [Authorize(ArilyPermissions.PriceCommitments.Create)]
    public async Task<PriceCommitmentDto> CreateAsync([FromBody] CreatePriceCommitmentDto input)
    {
        var dto = await _appService.CreateAsync(input);
        _logger.LogInformation("CreatePriceCommitment: id={Id} no={No}", dto.Id, dto.No);
        return dto;
    }

    [HttpPut("{id:guid}")]
    [Authorize(ArilyPermissions.PriceCommitments.Edit)]
    public Task<PriceCommitmentDto> UpdateAsync(Guid id, [FromBody] UpdatePriceCommitmentDto input)
    {
        _logger.LogInformation("UpdatePriceCommitment: id={Id}", id);
        return _appService.UpdateAsync(id, input);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.PriceCommitments.Edit)]
    public Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeletePriceCommitment: id={Id}", id);
        return _appService.DeleteAsync(id);
    }

    [HttpPost("{id:guid}/send")]
    [Authorize(ArilyPermissions.PriceCommitments.Edit)]
    public Task<PriceCommitmentDto> SendAsync(Guid id)
    {
        _logger.LogInformation("SendPriceCommitment: id={Id}", id);
        return _appService.SendAsync(id);
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(ArilyPermissions.PriceCommitments.Cancel)]
    public Task<PriceCommitmentDto> CancelAsync(Guid id, [FromBody] CancelPriceCommitmentDto input)
    {
        _logger.LogInformation("CancelPriceCommitment: id={Id}", id);
        return _appService.CancelAsync(id, input);
    }
}
