using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.FarmerLinks;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.FarmerLinks;

/// <summary>Quản trị link xem công nợ của nông dân. Không log secret/Url.</summary>
[ApiController]
[Route("api/app/farmer-access-links")]
public class FarmerAccessLinkController : ArilyController
{
    private readonly IFarmerAccessLinkAppService _appService;
    private readonly ILogger<FarmerAccessLinkController> _logger;

    public FarmerAccessLinkController(IFarmerAccessLinkAppService appService, ILogger<FarmerAccessLinkController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpPost]
    [Authorize(ArilyPermissions.FarmerAccessLinks.Issue)]
    public async Task<IssueFarmerAccessLinkResult> IssueAsync([FromQuery] Guid farmerId, [FromBody] IssueFarmerAccessLinkInput input)
    {
        _logger.LogInformation("IssueFarmerAccessLink: farmerId={FarmerId}", farmerId);
        return await _appService.IssueAsync(farmerId, input);
    }

    [HttpGet]
    [Authorize(ArilyPermissions.FarmerAccessLinks.Default)]
    public async Task<List<FarmerAccessLinkDto>> GetListAsync([FromQuery] Guid farmerId)
    {
        return await _appService.GetListAsync(farmerId);
    }

    [HttpPost("{id:guid}/revoke")]
    [Authorize(ArilyPermissions.FarmerAccessLinks.Revoke)]
    public async Task<FarmerAccessLinkDto> RevokeAsync(Guid id, [FromBody] RevokeFarmerAccessLinkInput input)
    {
        _logger.LogInformation("RevokeFarmerAccessLink: id={Id}", id);
        return await _appService.RevokeAsync(id, input);
    }
}
