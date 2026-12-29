using System;
using System.Threading.Tasks;
using Arily.Inventory.LotTrace;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Arily.Controllers.Inventory;

/// <summary>Quản trị link truy xuất của lô. Không log token/Url.</summary>
[ApiController]
[Route("api/app/lots/{lotId:guid}/trace-link")]
[Authorize(ArilyPermissions.Lots.Trace)]
public class LotTraceController : ArilyController
{
    private readonly ILotTraceAppService _appService;

    public LotTraceController(ILotTraceAppService appService)
    {
        _appService = appService;
    }

    [HttpPost]
    public Task<CreateLotTraceLinkResult> CreateAsync(Guid lotId) => _appService.CreateAsync(lotId);

    [HttpDelete]
    public Task RevokeAsync(Guid lotId) => _appService.RevokeAsync(lotId);
}
