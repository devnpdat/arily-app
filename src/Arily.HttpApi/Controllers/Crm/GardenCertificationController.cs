using System;
using System.Threading.Tasks;
using Arily.Crm.FarmerGardens;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Crm;

[ApiController]
[Route("api/app/farmer-gardens")]
[Authorize(ArilyPermissions.FarmerGardens.Default)]
public class GardenCertificationController : ArilyController
{
    private readonly IGardenCertificationAppService _service;
    private readonly IFarmerGardenAppService _gardenService;
    private readonly ILogger<GardenCertificationController> _logger;

    public GardenCertificationController(
        IGardenCertificationAppService service,
        IFarmerGardenAppService gardenService,
        ILogger<GardenCertificationController> logger)
    {
        _service = service;
        _gardenService = gardenService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<PagedResultDto<FarmerGardenDto>> GetFilteredListAsync([FromQuery] GetFarmerGardensInput input)
    {
        _logger.LogInformation("GetFarmerGardensFiltered: certType={Type} hasCode={HasCode}",
            input.CertificationType, input.HasGrowingAreaCode);
        return await _gardenService.GetFilteredListAsync(input);
    }

    [HttpGet("{gardenId:guid}/certifications")]
    public async Task<ListResultDto<GardenCertificationDto>> GetListAsync(Guid gardenId)
    {
        _logger.LogInformation("GetGardenCertifications: gardenId={GardenId}", gardenId);
        return await _service.GetListAsync(gardenId);
    }

    [HttpPost("{gardenId:guid}/certifications")]
    [Authorize(ArilyPermissions.FarmerGardens.Edit)]
    public async Task<GardenCertificationDto> CreateAsync(Guid gardenId, [FromBody] CreateUpdateGardenCertificationDto input)
    {
        _logger.LogInformation("CreateGardenCertification: gardenId={GardenId} type={Type}", gardenId, input.Type);
        return await _service.CreateAsync(gardenId, input);
    }

    [HttpPut("certifications/{id:guid}")]
    [Authorize(ArilyPermissions.FarmerGardens.Edit)]
    public async Task<GardenCertificationDto> UpdateAsync(Guid id, [FromBody] CreateUpdateGardenCertificationDto input)
    {
        _logger.LogInformation("UpdateGardenCertification: id={Id}", id);
        return await _service.UpdateAsync(id, input);
    }

    [HttpDelete("certifications/{id:guid}")]
    [Authorize(ArilyPermissions.FarmerGardens.Edit)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteGardenCertification: id={Id}", id);
        await _service.DeleteAsync(id);
    }

    [HttpGet("certifications/expiring")]
    public async Task<ListResultDto<ExpiringGardenCertificationDto>> GetExpiringAsync([FromQuery] int withinDays = 30)
    {
        _logger.LogInformation("GetExpiringGardenCertifications: withinDays={Days}", withinDays);
        return await _service.GetExpiringAsync(withinDays);
    }
}
