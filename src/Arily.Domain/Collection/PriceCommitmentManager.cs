using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace Arily.Collection;

/// <summary>P3-04: tạo giá hẹn (kiểm tra nông dân/sản phẩm/vườn, sinh số GH-{năm}-{6 chữ số}).</summary>
public class PriceCommitmentManager : DomainService
{
    private static readonly TimeSpan NumberLockTimeout = TimeSpan.FromSeconds(10);

    private readonly IRepository<PriceCommitment, Guid> _repository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly IDataFilter _dataFilter;

    public PriceCommitmentManager(
        IRepository<PriceCommitment, Guid> repository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<Product, Guid> productRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        IAbpDistributedLock distributedLock,
        IDataFilter dataFilter)
    {
        _repository = repository;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _gardenRepository = gardenRepository;
        _distributedLock = distributedLock;
        _dataFilter = dataFilter;
    }

    public async Task<PriceCommitment> CreateAsync(
        Guid farmerId,
        Guid productId,
        Guid? gardenId,
        decimal pricePerKg,
        decimal? estimatedKg,
        DateOnly harvestFrom,
        DateOnly harvestTo,
        string? note)
    {
        var farmers = await _farmerRepository.GetQueryableAsync();
        if (!await AsyncExecuter.AnyAsync(farmers.Where(x => x.Id == farmerId)))
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentFarmerNotFound);

        var products = await _productRepository.GetQueryableAsync();
        if (!await AsyncExecuter.AnyAsync(products.Where(x => x.Id == productId)))
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentProductNotFound);

        await EnsureGardenBelongsToFarmerAsync(gardenId, farmerId);

        var no = await NextNoAsync(Clock.Now.Year);
        var entity = new PriceCommitment(
            GuidGenerator.Create(), CurrentTenant.Id, no, farmerId, productId, gardenId,
            pricePerKg, estimatedKg, harvestFrom, harvestTo, note);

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
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentGardenMismatch);
    }

    private async Task<string> NextNoAsync(int year)
    {
        var key = $"PriceCommitmentNo:{CurrentTenant.Id}:{year}";
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;

        if (uow == null || !uow.Items.ContainsKey(key))
        {
            var handle = await _distributedLock.TryAcquireAsync(key, NumberLockTimeout);
            if (handle == null)
                throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentNumberGenerationFailed);

            if (uow == null)
            {
                await handle.DisposeAsync();
            }
            else
            {
                uow.Items[key] = handle;
                uow.Disposed += (_, _) => handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }

        var prefix = $"GH-{year}-";
        List<string> numbers;
        // Tính cả bản ghi đã xoá mềm vì chỉ index lọc IsDeleted = false, nhưng không tái sử dụng số cũ cho dễ đối chiếu.
        using (_dataFilter.Disable<ISoftDelete>())
        {
            var query = await _repository.GetQueryableAsync();
            numbers = await AsyncExecuter.ToListAsync(
                query.Where(x => x.No.StartsWith(prefix))
                    .OrderByDescending(x => x.No)
                    .Select(x => x.No)
                    .Take(1));
        }

        var last = 0;
        if (numbers.Count == 1
            && int.TryParse(numbers[0].AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            last = parsed;

        return prefix + (last + 1).ToString("D6", CultureInfo.InvariantCulture);
    }
}
