using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.Consents;

/// <summary>Consent của nông dân. Không log ghi chú chứng cứ hay SĐT.</summary>
[ApiController]
[Route("api/app/farmers/{farmerId:guid}/consents")]
[Authorize(ArilyPermissions.Consents.Default)]
public class ConsentController : ArilyController
{
    private readonly IConsentAppService _appService;
    private readonly ILogger<ConsentController> _logger;

    public ConsentController(IConsentAppService appService, ILogger<ConsentController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(ArilyPermissions.Consents.Default)]
    public async Task<List<ConsentDto>> GetListAsync(Guid farmerId)
    {
        _logger.LogInformation("GetConsents: farmerId={FarmerId}", farmerId);
        return await _appService.GetListAsync(farmerId);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.Consents.Manage)]
    public async Task<ConsentDto> GrantAsync(Guid farmerId, [FromBody] GrantConsentInput input)
    {
        _logger.LogInformation("GrantConsent: farmerId={FarmerId} purpose={Purpose} channel={Channel}", farmerId, input.Purpose, input.Channel);
        return await _appService.GrantAsync(farmerId, input);
    }

    [HttpPost("{id:guid}/revoke")]
    [Authorize(ArilyPermissions.Consents.Manage)]
    public async Task<ConsentDto> RevokeAsync(Guid farmerId, Guid id, [FromBody] RevokeConsentInput input)
    {
        _logger.LogInformation("RevokeConsent: farmerId={FarmerId} id={Id}", farmerId, id);
        return await _appService.RevokeAsync(farmerId, id, input);
    }
}
