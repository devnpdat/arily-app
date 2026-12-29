using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Arily.PriceBoard;

public interface IPriceBoardAppService : IApplicationService
{
    Task<PriceBoardEntryDto> PublishAsync(PublishPriceInput input);

    Task<List<TodayPriceDto>> GetTodayAsync(Guid productId);

    Task<List<PriceBoardEntryDto>> GetHistoryAsync(Guid productId, DateOnly from, DateOnly to);

    Task<List<PriceBoardEntryDto>> GetVersionsAsync(Guid id);
}
