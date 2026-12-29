using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;

namespace Arily.PriceBoard;

/// <summary>Bảng giá niêm yết. Quyền kiểm tra ở cả Controller và AppService.</summary>
[RemoteService(IsEnabled = false)]
[Authorize(ArilyPermissions.PriceBoard.Default)]
public class PriceBoardAppService : ArilyAppService, IPriceBoardAppService
{
    private readonly PriceBoardManager _manager;

    public PriceBoardAppService(PriceBoardManager manager)
    {
        _manager = manager;
    }

    [Authorize(ArilyPermissions.PriceBoard.Publish)]
    public async Task<PriceBoardEntryDto> PublishAsync(PublishPriceInput input)
    {
        var entry = await _manager.PublishAsync(
            input.ProductId,
            input.Grade,
            input.UnitPricePerKg,
            input.Note,
            input.SessionNo,
            input.ClientRequestId,
            input.ConfirmLargeChange);
        return Map(entry);
    }

    public async Task<List<TodayPriceDto>> GetTodayAsync(Guid productId)
    {
        var today = _manager.TodayVn();
        var current = await _manager.GetEffectiveOnDateAsync(productId, today);
        var yesterday = (await _manager.GetEffectiveOnDateAsync(productId, today.AddDays(-1)))
            .ToDictionary(x => (x.SessionNo, x.Grade), x => x.UnitPricePerKg);

        return current.Select(x =>
        {
            var dto = ObjectMapper.Map<PriceBoardEntry, TodayPriceDto>(x);
            if (yesterday.TryGetValue((x.SessionNo, x.Grade), out var old))
            {
                dto.YesterdayPricePerKg = old;
                dto.ChangeAmount = x.UnitPricePerKg - old;
                dto.ChangePercent = Math.Round((x.UnitPricePerKg - old) / old * 100m, 2);
            }
            return dto;
        }).ToList();
    }

    public async Task<List<PriceBoardEntryDto>> GetHistoryAsync(Guid productId, DateOnly from, DateOnly to)
    {
        var items = await _manager.GetHistoryAsync(productId, from, to);
        return items.Select(Map).ToList();
    }

    public async Task<List<PriceBoardEntryDto>> GetVersionsAsync(Guid id)
    {
        var items = await _manager.GetVersionsAsync(id);
        return items.Select(Map).ToList();
    }

    private PriceBoardEntryDto Map(PriceBoardEntry x) => ObjectMapper.Map<PriceBoardEntry, PriceBoardEntryDto>(x);
}
