using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection.HarvestForecasts;
using Arily.Crm;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
public class HarvestForecastAppService : ArilyAppService, IHarvestForecastAppService
{
    public const int MaxCalendarDays = 180;

    private readonly IRepository<HarvestForecast, Guid> _repository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly HarvestForecastManager _manager;

    public HarvestForecastAppService(
        IRepository<HarvestForecast, Guid> repository,
        IRepository<Product, Guid> productRepository,
        IRepository<Farmer, Guid> farmerRepository,
        HarvestForecastManager manager)
    {
        _farmerRepository = farmerRepository;
        _repository = repository;
        _productRepository = productRepository;
        _manager = manager;
    }

    public async Task<PagedResultDto<HarvestForecastDto>> GetListAsync(GetHarvestForecastListInput input)
    {
        var query = (await _repository.GetQueryableAsync())
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.ProductId.HasValue, x => x.ProductId == input.ProductId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value)
            // Giao với [From, To]: bắt đầu trước To và kết thúc sau From.
            .WhereIf(input.From.HasValue, x => x.ExpectedTo >= input.From!.Value)
            .WhereIf(input.To.HasValue, x => x.ExpectedFrom <= input.To!.Value);

        var total = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderBy(x => x.ExpectedFrom).ThenBy(x => x.CreationTime).Skip(input.SkipCount).Take(input.MaxResultCount));

        return new PagedResultDto<HarvestForecastDto>(total, ObjectMapper.Map<List<HarvestForecast>, List<HarvestForecastDto>>(items));
    }

    public async Task<HarvestForecastDto> CreateAsync(CreateHarvestForecastDto input)
    {
        var entity = await _manager.CreateAsync(
            input.FarmerId, input.ProductId, input.GardenId, input.ExpectedFrom, input.ExpectedTo,
            input.EstimatedKg, input.Note, HarvestForecastSource.Staff, null);
        return ObjectMapper.Map<HarvestForecast, HarvestForecastDto>(entity);
    }

    public async Task<HarvestForecastDto> UpdateAsync(Guid id, UpdateHarvestForecastDto input)
    {
        var entity = await GetEntityAsync(id);
        if (entity.Status != HarvestForecastStatus.Active)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastInvalidTransition);

        await _manager.EnsureGardenBelongsToFarmerAsync(input.GardenId, entity.FarmerId);
        entity.Update(input.GardenId, input.ExpectedFrom, input.ExpectedTo, input.EstimatedKg, input.Note, _manager.TodayVn());
        await _repository.UpdateAsync(entity);
        return ObjectMapper.Map<HarvestForecast, HarvestForecastDto>(entity);
    }

    public async Task<HarvestForecastDto> CancelAsync(Guid id)
    {
        var entity = await GetEntityAsync(id);
        entity.Cancel();
        await _repository.UpdateAsync(entity);
        return ObjectMapper.Map<HarvestForecast, HarvestForecastDto>(entity);
    }

    public async Task<HarvestForecastDto> MarkHarvestedAsync(Guid id)
    {
        var entity = await GetEntityAsync(id);
        entity.MarkHarvested();
        await _repository.UpdateAsync(entity);
        return ObjectMapper.Map<HarvestForecast, HarvestForecastDto>(entity);
    }

    public async Task<HarvestCalendarDto> GetCalendarAsync(GetHarvestCalendarInput input)
    {
        if (input.From > input.To || input.To.DayNumber - input.From.DayNumber > MaxCalendarDays)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastCalendarRangeInvalid);

        // Gộp trong DB theo (ngày bắt đầu, sản phẩm, nông dân); chỉ lấy cột số liệu, không có tên/SĐT.
        // Gộp tiếp theo tuần ở bộ nhớ vì dịch "thứ Hai của tuần" từ DateOnly không ổn định giữa Npgsql và SQLite.
        // Vùng = Farmer.ProvinceCode (join chỉ đọc, left join để không mất dự báo của nông dân đã xoá mềm).
        var forecasts = (await _repository.GetQueryableAsync())
            .Where(x => x.Status == HarvestForecastStatus.Active
                        && x.ExpectedFrom >= input.From && x.ExpectedFrom <= input.To)
            .WhereIf(input.ProductId.HasValue, x => x.ProductId == input.ProductId!.Value);
        var farmers = await _farmerRepository.GetQueryableAsync();

        var joined = from f in forecasts
                     join fm in farmers on f.FarmerId equals fm.Id into fj
                     from fm in fj.DefaultIfEmpty()
                     select new { f.ExpectedFrom, f.ProductId, f.FarmerId, f.EstimatedKg, Province = fm.ProvinceCode };

        if (!string.IsNullOrWhiteSpace(input.ProvinceCode))
        {
            var province = input.ProvinceCode.Trim();
            joined = joined.Where(x => x.Province == province);
        }

        var grouped = await AsyncExecuter.ToListAsync(
            joined.GroupBy(x => new { x.ExpectedFrom, x.ProductId, x.Province, x.FarmerId })
                .Select(g => new
                {
                    g.Key.ExpectedFrom,
                    g.Key.ProductId,
                    g.Key.Province,
                    g.Key.FarmerId,
                    Count = g.Count(),
                    Kg = g.Sum(x => x.EstimatedKg)
                }));

        var rows = grouped
            .GroupBy(x => new { Week = WeekStart(x.ExpectedFrom), x.ProductId, Region = string.IsNullOrWhiteSpace(x.Province) ? null : x.Province })
            .Select(g => new HarvestCalendarRowDto
            {
                WeekStart = g.Key.Week,
                ProductId = g.Key.ProductId,
                RegionCode = g.Key.Region,
                ForecastCount = g.Sum(x => x.Count),
                FarmerCount = g.Select(x => x.FarmerId).Distinct().Count(),
                TotalEstimatedKg = g.Sum(x => x.Kg ?? 0m)
            })
            .OrderBy(x => x.WeekStart)
            .ToList();

        var productIds = rows.Select(x => x.ProductId).Distinct().ToList();
        var names = new Dictionary<Guid, string>();
        if (productIds.Count > 0)
        {
            var products = (await _productRepository.GetQueryableAsync()).Where(x => productIds.Contains(x.Id));
            var list = await AsyncExecuter.ToListAsync(products.Select(x => new { x.Id, x.Name }));
            names = list.ToDictionary(x => x.Id, x => x.Name);
        }

        foreach (var row in rows)
            row.ProductName = names.TryGetValue(row.ProductId, out var n) ? n : string.Empty;

        return new HarvestCalendarDto { Rows = rows.OrderBy(x => x.WeekStart).ThenBy(x => x.ProductName).ToList() };
    }

    /// <summary>Thứ Hai của tuần chứa ngày d.</summary>
    public static DateOnly WeekStart(DateOnly d)
        => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    private async Task<HarvestForecast> GetEntityAsync(Guid id)
    {
        var query = (await _repository.GetQueryableAsync()).Where(x => x.Id == id);
        return await AsyncExecuter.FirstOrDefaultAsync(query)
               ?? throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastNotFound);
    }
}
