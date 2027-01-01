using System;
using System.Threading.Tasks;
using Arily.Plans;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Arily.Controllers.Plans;

[ApiController]
[Route("api/app/plan")]
[Authorize]
public class PlanController : ArilyController
{
    private readonly IPlanAppService _appService;

    public PlanController(IPlanAppService appService)
    {
        _appService = appService;
    }

    /// <summary>Gói và mức đã dùng của tenant hiện tại (host: không giới hạn).</summary>
    [HttpGet("current")]
    public Task<PlanDto> GetCurrentAsync() => _appService.GetCurrentAsync();

    /// <summary>Chỉ host: gán gói Trial/Basic/Pro cho tenant.</summary>
    [HttpPut("tenant/{id:guid}")]
    [Authorize(Roles = "admin")]
    public Task<PlanDto> SetTenantPlanAsync(Guid id, [FromBody] SetTenantPlanInput input) =>
        _appService.SetTenantPlanAsync(id, input);
}
