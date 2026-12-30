using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.FarmerLinks;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.FarmerLinks;

/// <summary>P3-07: nhân viên xem các bản đã xuất và thu hồi. KHÔNG có API xuất sổ thay nông dân.</summary>
[ApiController]
[Route("api/app/credit-statements")]
public class CreditStatementController : ArilyController
{
    private readonly ICreditStatementAppService _appService;
    private readonly ILogger<CreditStatementController> _logger;

    public CreditStatementController(ICreditStatementAppService appService, ILogger<CreditStatementController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(ArilyPermissions.CreditStatements.Default)]
    public Task<List<CreditStatementIssueDto>> GetListAsync([FromQuery] Guid farmerId)
        => _appService.GetListAsync(farmerId);

    [HttpPost("{id:guid}/revoke")]
    [Authorize(ArilyPermissions.CreditStatements.Revoke)]
    public async Task<CreditStatementIssueDto> RevokeAsync(Guid id, [FromBody] RevokeCreditStatementInput input)
    {
        _logger.LogInformation("RevokeCreditStatement: id={Id}", id);
        return await _appService.RevokeAsync(id, input);
    }
}
