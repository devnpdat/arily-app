using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.PriceBoard;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Arily.Collection;

/// <summary>P3-06: tạo dự báo thu hoạch (kiểm tra nông dân/sản phẩm/vườn, giới hạn số dự báo Active mỗi nông dân).</summary>
public class HarvestForecastManager : DomainService
{
    private readonly IRepository<HarvestForecast, Guid> _repository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly FarmerDebtLedgerManager _ledgerManager;

    public HarvestForecastManager(
        IRepository<HarvestForecast, Guid> repository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<Product, Guid> productRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        FarmerDebtLedgerManager ledgerManager)
    {
        _repository = repository;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _gardenRepository = gardenRepository;
        _ledgerManager = ledgerManager;
    }

    public DateOnly TodayVn() => PriceBoardManager.ToVnDate(Clock.Now.ToUniversalTime());

    public async Task<HarvestForecast> CreateAsync(
        Guid farmerId,
        Guid productId,
        Guid? gardenId,
        DateOnly expectedFrom,
        DateOnly expectedTo,
        decimal? estimatedKg,
        string? note,
        HarvestForecastSource source,
        string? reportedIpHash)
    {
        // Khoá nông dân trước khi đếm để giới hạn 20 dự báo Active không bị vượt khi gửi đồng thời.
        await _ledgerManager.AcquireFarmerLockAsync(farmerId);

        var farmers = await _farmerRepository.GetQueryableAsync();
        if (!await AsyncExecuter.AnyAsync(farmers.Where(x => x.Id == farmerId)))
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastFarmerNotFound);

        var products = await _productRepository.GetQueryableAsync();
        if (!await AsyncExecuter.AnyAsync(products.Where(x => x.Id == productId && x.Status == CommonStatus.Active)))
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastProductNotFound);

        await EnsureGardenBelongsToFarmerAsync(gardenId, farmerId);

        var entity = new HarvestForecast(
            GuidGenerator.Create(), CurrentTenant.Id, farmerId, gardenId, productId,
            expectedFrom, expectedTo, estimatedKg, note, source, reportedIpHash, TodayVn());

        var forecasts = await _repository.GetQueryableAsync();
        var active = await AsyncExecuter.CountAsync(
            forecasts.Where(x => x.FarmerId == farmerId && x.Status == HarvestForecastStatus.Active));
        if (active >= HarvestForecast.MaxActivePerFarmer)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastTooManyActive);

        await _repository.InsertAsync(entity, autoSave: true);
        return entity;
    }

    /// <summary>Vườn (nếu có) phải thuộc đúng nông dân. Repository đã lọc theo tenant và bỏ bản ghi đã xoá.</summary>
    public async Task EnsureGardenBelongsToFarmerAsync(Guid? gardenId, Guid farmerId)
    {
        if (!gardenId.HasValue)
            return;
        var gardens = (await _gardenRepository.GetQueryableAsync())
            .Where(x => x.Id == gardenId.Value && x.FarmerId == farmerId);
        if (!await AsyncExecuter.AnyAsync(gardens))
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastGardenMismatch);
    }
}
