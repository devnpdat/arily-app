using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Enums;
using Arily.Inventory.Lots;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Inventory;

[RemoteService(IsEnabled = false)]
public class LotAppService : ArilyAppService, ILotAppService
{
    private const string DomesticMarket = "VN";

    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly IRepository<GardenCertification, Guid> _certificationRepository;

    public LotAppService(
        IRepository<Lot, Guid> lotRepository,
        IRepository<GardenCertification, Guid> certificationRepository)
    {
        _lotRepository = lotRepository;
        _certificationRepository = certificationRepository;
    }

    public async Task<LotDto> GetAsync(Guid id)
    {
        var lot = await _lotRepository.GetAsync(id);
        var dto = ObjectMapper.Map<Lot, LotDto>(lot);
        await FillComplianceWarningsAsync(new List<Lot> { lot }, new List<LotDto> { dto });
        return dto;
    }

    public async Task<PagedResultDto<LotDto>> GetListAsync(GetLotListInput input)
    {
        var query = await _lotRepository.GetQueryableAsync();

        query = query
            .WhereIf(input.WarehouseId.HasValue, x => x.WarehouseId == input.WarehouseId!.Value)
            .WhereIf(input.ProductId.HasValue, x => x.ProductId == input.ProductId!.Value)
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);

        var lots = await AsyncExecuter.ToListAsync(
            query
                .OrderByDescending(x => x.ReceivedAt)
                .ThenBy(x => x.Id)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        var dtos = ObjectMapper.Map<List<Lot>, List<LotDto>>(lots);
        await FillComplianceWarningsAsync(lots, dtos);
        return new PagedResultDto<LotDto>(totalCount, dtos);
    }

    public async Task<LotDto> CreateAsync(CreateLotDto input)
    {
        var lot = new Lot(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.LotCode,
            input.PurchaseOrderId,
            input.FarmerId,
            input.ProductId,
            input.WarehouseId,
            input.ReceivedQuantityKg,
            input.ReceivedAt
        );

        lot.Note = input.Note;

        await _lotRepository.InsertAsync(lot);

        var dto = ObjectMapper.Map<Lot, LotDto>(lot);
        await FillComplianceWarningsAsync(new List<Lot> { lot }, new List<LotDto> { dto });
        return dto;
    }

    /// <summary>
    /// Trường null = giữ nguyên; cờ Clear* = xoá (ưu tiên hơn giá trị). Chuẩn hoá và kiểm tra xong mới gán nên lỗi không để lô nửa vời.
    /// </summary>
    public async Task<LotDto> UpdateOriginAsync(Guid id, UpdateLotOriginDto input)
    {
        var lot = await _lotRepository.GetAsync(id);

        var growingAreaCode = input.ClearGrowingAreaCode ? null
            : string.IsNullOrWhiteSpace(input.GrowingAreaCode) ? lot.GrowingAreaCode : input.GrowingAreaCode;
        var packingHouseCode = input.ClearPackingHouseCode ? null
            : string.IsNullOrWhiteSpace(input.PackingHouseCode) ? lot.PackingHouseCode : input.PackingHouseCode;
        var harvestDate = input.ClearHarvestDate ? null : input.HarvestDate ?? lot.HarvestDate;
        var destinationMarket = input.ClearDestinationMarket ? null
            : string.IsNullOrWhiteSpace(input.DestinationMarket) ? lot.DestinationMarket : input.DestinationMarket;

        lot.SetOrigin(growingAreaCode, packingHouseCode, harvestDate, destinationMarket);
        await _lotRepository.UpdateAsync(lot);

        var dto = ObjectMapper.Map<Lot, LotDto>(lot);
        await FillComplianceWarningsAsync(new List<Lot> { lot }, new List<LotDto> { dto });
        return dto;
    }

    public async Task DeleteAsync(Guid id)
    {
        await _lotRepository.DeleteAsync(id);
    }

    /// <summary>
    /// Tính cảnh báo cho cả trang lô bằng đúng 1 query chứng nhận (theo tập vườn của trang), không N+1.
    /// GardenCertificationExpired: vườn có chứng nhận đã hết hạn (ExpiryDate &lt; hôm nay, giờ VN)
    /// và không có chứng nhận cùng loại còn hạn.
    /// </summary>
    private async Task FillComplianceWarningsAsync(IReadOnlyList<Lot> lots, IReadOnlyList<LotDto> dtos)
    {
        var gardenIds = lots.Where(l => l.GardenId.HasValue).Select(l => l.GardenId!.Value).Distinct().ToList();

        var expiredByGarden = new Dictionary<Guid, bool>();
        if (gardenIds.Count > 0)
        {
            var today = VietnamDate.Today(Clock.Now);
            var certQuery = (await _certificationRepository.GetQueryableAsync())
                .Where(c => gardenIds.Contains(c.FarmerGardenId))
                .Select(c => new { c.FarmerGardenId, c.Type, c.ExpiryDate });
            var certs = await AsyncExecuter.ToListAsync(certQuery);

            foreach (var byGarden in certs.GroupBy(c => c.FarmerGardenId))
            {
                var hasUncoveredExpired = byGarden
                    .GroupBy(c => c.Type)
                    .Any(t => t.Any(c => c.ExpiryDate < today) && !t.Any(c => c.ExpiryDate >= today));
                expiredByGarden[byGarden.Key] = hasUncoveredExpired;
            }
        }

        for (var i = 0; i < lots.Count; i++)
        {
            var lot = lots[i];
            var warnings = new List<string>();

            var isExport = lot.DestinationMarket != null && lot.DestinationMarket != DomesticMarket;
            if (isExport)
            {
                if (string.IsNullOrEmpty(lot.GrowingAreaCode))
                    warnings.Add(LotComplianceWarnings.MissingGrowingAreaCode);
                if (string.IsNullOrEmpty(lot.PackingHouseCode))
                    warnings.Add(LotComplianceWarnings.MissingPackingHouseCode);
                if (!lot.HarvestDate.HasValue)
                    warnings.Add(LotComplianceWarnings.MissingHarvestDate);
            }

            if (lot.GardenId.HasValue
                && expiredByGarden.TryGetValue(lot.GardenId.Value, out var expired) && expired)
                warnings.Add(LotComplianceWarnings.GardenCertificationExpired);

            dtos[i].ComplianceWarnings = warnings.ToArray();
        }
    }
}
