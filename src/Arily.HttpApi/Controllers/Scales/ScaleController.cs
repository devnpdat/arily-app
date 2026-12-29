using System;
using System.Threading.Tasks;
using Arily.Permissions;
using Arily.Scales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Scales;

[ApiController]
[Route("api/app/scales")]
[Authorize(ArilyPermissions.Scales.Default)]
public class ScaleController : ArilyController
{
    private readonly IScaleAppService _scaleAppService;
    private readonly ILogger<ScaleController> _logger;

    public ScaleController(IScaleAppService scaleAppService, ILogger<ScaleController> logger)
    {
        _scaleAppService = scaleAppService;
        _logger = logger;
    }

    [HttpGet("{id:guid}")]
    public async Task<ScaleDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetScale: id={Id}", id);
        return await _scaleAppService.GetAsync(id);
    }

    [HttpGet]
    public async Task<PagedResultDto<ScaleDto>> GetListAsync([FromQuery] GetScaleListInput input)
    {
        _logger.LogInformation("GetScaleList: isActive={IsActive}", input.IsActive);
        return await _scaleAppService.GetListAsync(input);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.Scales.Create)]
    public async Task<ScaleDto> CreateAsync([FromBody] CreateScaleDto input)
    {
        _logger.LogInformation("CreateScale: code={Code}", input.Code);
        return await _scaleAppService.CreateAsync(input);
    }

    [HttpPut("{id:guid}")]
    [Authorize(ArilyPermissions.Scales.Edit)]
    public async Task<ScaleDto> UpdateAsync(Guid id, [FromBody] UpdateScaleDto input)
    {
        _logger.LogInformation("UpdateScale: id={Id}", id);
        return await _scaleAppService.UpdateAsync(id, input);
    }

    [HttpPost("{id:guid}/deactivate")]
    [Authorize(ArilyPermissions.Scales.Delete)]
    public async Task<ScaleDto> DeactivateAsync(Guid id)
    {
        _logger.LogInformation("DeactivateScale: id={Id}", id);
        return await _scaleAppService.DeactivateAsync(id);
    }
}
