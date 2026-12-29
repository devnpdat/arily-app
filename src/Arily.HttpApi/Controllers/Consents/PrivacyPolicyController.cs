using System;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.Consents;

[ApiController]
[Route("api/app/privacy-policies")]
[Authorize(ArilyPermissions.PrivacyPolicies.Default)]
public class PrivacyPolicyController : ArilyController
{
    private readonly IPrivacyPolicyAppService _appService;
    private readonly ILogger<PrivacyPolicyController> _logger;

    public PrivacyPolicyController(IPrivacyPolicyAppService appService, ILogger<PrivacyPolicyController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet("current")]
    [Authorize(ArilyPermissions.PrivacyPolicies.Default)]
    public async Task<PrivacyPolicyVersionDto?> GetCurrentAsync()
        => await _appService.GetCurrentAsync();

    [HttpPost]
    [Authorize(ArilyPermissions.PrivacyPolicies.Manage)]
    public async Task<PrivacyPolicyVersionDto> CreateAsync([FromBody] CreatePrivacyPolicyVersionInput input)
    {
        _logger.LogInformation("CreatePrivacyPolicyVersion");
        return await _appService.CreateAsync(input);
    }

    [HttpPost("{id:guid}/activate")]
    [Authorize(ArilyPermissions.PrivacyPolicies.Manage)]
    public async Task<PrivacyPolicyVersionDto> ActivateAsync(Guid id)
    {
        _logger.LogInformation("ActivatePrivacyPolicyVersion: id={Id}", id);
        return await _appService.ActivateAsync(id);
    }
}
