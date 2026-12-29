using System;
using System.Threading.Tasks;
using Arily.Collection.HarvestForecasts;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Collection;

[ApiController]
[Route("api/app/harvest-forecasts")]
[Authorize(ArilyPermissions.HarvestForecasts.Default)]
public class HarvestForecastController : ArilyController
{
    private readonly IHarvestForecastAppService _appService;
    private readonly ILogger<HarvestForecastController> _logger;

    public HarvestForecastController(IHarvestForecastAppService appService, ILogger<HarvestForecastController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet]
    public Task<PagedResultDto<HarvestForecastDto>> GetListAsync([FromQuery] GetHarvestForecastListInput input)
        => _appService.GetListAsync(input);

    [HttpGet("calendar")]
    public Task<HarvestCalendarDto> GetCalendarAsync([FromQuery] GetHarvestCalendarInput input)
        => _appService.GetCalendarAsync(input);

    [HttpPost]
    [Authorize(ArilyPermissions.HarvestForecasts.Manage)]
    public async Task<HarvestForecastDto> CreateAsync([FromBody] CreateHarvestForecastDto input)
    {
        var dto = await _appService.CreateAsync(input);
        _logger.LogInformation("CreateHarvestForecast: id={Id}", dto.Id);
        return dto;
    }

    [HttpPut("{id:guid}")]
    [Authorize(ArilyPermissions.HarvestForecasts.Manage)]
    public Task<HarvestForecastDto> UpdateAsync(Guid id, [FromBody] UpdateHarvestForecastDto input)
    {
        _logger.LogInformation("UpdateHarvestForecast: id={Id}", id);
        return _appService.UpdateAsync(id, input);
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(ArilyPermissions.HarvestForecasts.Manage)]
    public Task<HarvestForecastDto> CancelAsync(Guid id)
    {
        _logger.LogInformation("CancelHarvestForecast: id={Id}", id);
        return _appService.CancelAsync(id);
    }

    [HttpPost("{id:guid}/mark-harvested")]
    [Authorize(ArilyPermissions.HarvestForecasts.Manage)]
    public Task<HarvestForecastDto> MarkHarvestedAsync(Guid id)
    {
        _logger.LogInformation("MarkHarvestedForecast: id={Id}", id);
        return _appService.MarkHarvestedAsync(id);
    }
}
