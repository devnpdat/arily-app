using System;
using System.Threading.Tasks;
using Arily.Inventory.Lots;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Inventory;

[ApiController]
[Route("api/app/lots")]
[Authorize(ArilyPermissions.Lots.Default)]
public class LotLabTestController : ArilyController
{
    private readonly ILotLabTestAppService _service;
    private readonly ILogger<LotLabTestController> _logger;

    public LotLabTestController(ILotLabTestAppService service, ILogger<LotLabTestController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet("{lotId:guid}/lab-tests")]
    public async Task<ListResultDto<LotLabTestDto>> GetListAsync(Guid lotId)
    {
        _logger.LogInformation("GetLotLabTests: lotId={LotId}", lotId);
        return await _service.GetListAsync(lotId);
    }

    [HttpPost("{lotId:guid}/lab-tests")]
    [Authorize(ArilyPermissions.Lots.LabTests)]
    public async Task<LotLabTestDto> CreateAsync(Guid lotId, [FromBody] CreateUpdateLotLabTestDto input)
    {
        _logger.LogInformation("CreateLotLabTest: lotId={LotId} analyte={Analyte}", lotId, input.Analyte);
        return await _service.CreateAsync(lotId, input);
    }

    [HttpPut("lab-tests/{id:guid}")]
    [Authorize(ArilyPermissions.Lots.LabTests)]
    public async Task<LotLabTestDto> UpdateAsync(Guid id, [FromBody] CreateUpdateLotLabTestDto input)
    {
        _logger.LogInformation("UpdateLotLabTest: id={Id}", id);
        return await _service.UpdateAsync(id, input);
    }

    [HttpDelete("lab-tests/{id:guid}")]
    [Authorize(ArilyPermissions.Lots.LabTests)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteLotLabTest: id={Id}", id);
        await _service.DeleteAsync(id);
    }
}
