using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Collection.HarvestForecasts;

public interface IHarvestForecastAppService : IApplicationService
{
    Task<PagedResultDto<HarvestForecastDto>> GetListAsync(GetHarvestForecastListInput input);
    Task<HarvestForecastDto> CreateAsync(CreateHarvestForecastDto input);
    Task<HarvestForecastDto> UpdateAsync(Guid id, UpdateHarvestForecastDto input);
    Task<HarvestForecastDto> CancelAsync(Guid id);
    Task<HarvestForecastDto> MarkHarvestedAsync(Guid id);
    Task<HarvestCalendarDto> GetCalendarAsync(GetHarvestCalendarInput input);
}
