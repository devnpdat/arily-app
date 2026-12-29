using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.Permissions;
using Arily.PriceBoard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Arily.Controllers.PriceBoard;

/// <summary>Bảng giá niêm yết của thương lái theo ngày/phiên (P1-05).</summary>
[ApiController]
[Route("api/app/price-board")]
public class PriceBoardController : ArilyController
{
    private readonly IPriceBoardAppService _appService;

    public PriceBoardController(IPriceBoardAppService appService)
    {
        _appService = appService;
    }

    [HttpPost]
    [Authorize(ArilyPermissions.PriceBoard.Publish)]
    public Task<PriceBoardEntryDto> PublishAsync([FromBody] PublishPriceInput input) => _appService.PublishAsync(input);

    [HttpGet("today")]
    [Authorize(ArilyPermissions.PriceBoard.Default)]
    public Task<List<TodayPriceDto>> GetTodayAsync([FromQuery] Guid productId) => _appService.GetTodayAsync(productId);

    [HttpGet("history")]
    [Authorize(ArilyPermissions.PriceBoard.Default)]
    public Task<List<PriceBoardEntryDto>> GetHistoryAsync(
        [FromQuery] Guid productId, [FromQuery] DateOnly from, [FromQuery] DateOnly to)
        => _appService.GetHistoryAsync(productId, from, to);

    [HttpGet("{id:guid}/versions")]
    [Authorize(ArilyPermissions.PriceBoard.Default)]
    public Task<List<PriceBoardEntryDto>> GetVersionsAsync(Guid id) => _appService.GetVersionsAsync(id);
}
