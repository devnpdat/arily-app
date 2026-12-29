using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Inventory.LotTrace;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Arily.Inventory;

/// <summary>
/// Nghiệp vụ của trang công khai /t/{token}. Không log token (chỉ log 8 ký tự đầu của hash), không ghi DB khi token sai.
/// Mọi trường hợp không xem được đều trả null để controller trả 404 giống hệt nhau.
/// </summary>
[RemoteService(IsEnabled = false)]
[DisableAuditing]
public class LotTracePublicAppService : ArilyAppService, ILotTracePublicAppService
{
    private const int VietnamUtcOffsetHours = 7;

    private readonly IRepository<LotTraceLink, Guid> _linkRepository;
    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IConsentChecker _consentChecker;
    private readonly ITenantStore _tenantStore;
    private readonly IDataFilter _dataFilter;

    public LotTracePublicAppService(
        IRepository<LotTraceLink, Guid> linkRepository,
        IRepository<Lot, Guid> lotRepository,
        IRepository<Product, Guid> productRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        IConsentChecker consentChecker,
        ITenantStore tenantStore,
        IDataFilter dataFilter)
    {
        _linkRepository = linkRepository;
        _lotRepository = lotRepository;
        _productRepository = productRepository;
        _farmerRepository = farmerRepository;
        _gardenRepository = gardenRepository;
        _consentChecker = consentChecker;
        _tenantStore = tenantStore;
        _dataFilter = dataFilter;
    }

    public async Task<PublicLotTraceDto?> GetAsync(string? token)
    {
        if (!FarmerAccessLinkManager.IsWellFormed(token))
            return null;

        var hash = FarmerAccessLinkManager.ComputeHash(token!);
        var shortHash = hash[..8];

        // Tra theo hash, không phụ thuộc tenant; sau đó chuyển sang tenant của link.
        LotTraceLink? link;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var query = (await _linkRepository.GetQueryableAsync()).Where(x => x.TokenHash == hash);
            link = await AsyncExecuter.FirstOrDefaultAsync(query);
        }

        if (link == null)
        {
            Logger.LogInformation("LotTrace: link not found, hash={Hash}", shortHash);
            return null;
        }

        var expected = Encoding.ASCII.GetBytes(hash);
        var actual = Encoding.ASCII.GetBytes(link.TokenHash);
        if (!CryptographicOperations.FixedTimeEquals(expected, actual) || link.Status != LotTraceLinkStatus.Active)
        {
            Logger.LogInformation("LotTrace: link not usable, hash={Hash}", shortHash);
            return null;
        }

        using (CurrentTenant.Change(link.TenantId))
        {
            // Tenant ngừng hoạt động hoặc không còn: coi như link đã thu hồi.
            string traderName = string.Empty;
            if (link.TenantId.HasValue)
            {
                var tenant = await _tenantStore.FindAsync(link.TenantId.Value);
                if (tenant == null || !tenant.IsActive)
                {
                    Logger.LogInformation("LotTrace: tenant inactive, hash={Hash}", shortHash);
                    return null;
                }
                traderName = tenant.Name;
            }

            // Lô đã xoá mềm bị lọc mặc định.
            var lotQuery = (await _lotRepository.GetQueryableAsync()).Where(x => x.Id == link.LotId);
            var lot = await AsyncExecuter.FirstOrDefaultAsync(lotQuery);
            if (lot == null)
            {
                Logger.LogInformation("LotTrace: lot missing, hash={Hash}", shortHash);
                return null;
            }

            var productQuery = (await _productRepository.GetQueryableAsync())
                .Where(x => x.Id == lot.ProductId).Select(x => x.Name);
            var productName = await AsyncExecuter.FirstOrDefaultAsync(productQuery);
            if (productName == null)
                return null;

            var dto = new PublicLotTraceDto
            {
                ProductName = productName,
                ReceivedDate = DateOnly.FromDateTime(lot.ReceivedAt.AddHours(VietnamUtcOffsetHours)),
                TraderName = traderName,
                LotCode = lot.LotCode,
                HasBoundary = false
            };

            // Vùng trồng và diện tích chỉ hiện khi nông dân còn consent Traceability.
            // Traceability không gắn kênh gửi tin: consent ở kênh Any hoặc WebLink đều được.
            if (await _consentChecker.HasConsentAsync(lot.FarmerId, ConsentPurpose.Traceability, ConsentChannel.Any)
                || await _consentChecker.HasConsentAsync(lot.FarmerId, ConsentPurpose.Traceability, ConsentChannel.WebLink))
                await FillOriginAsync(dto, lot);

            return dto;
        }
    }

    private async Task FillOriginAsync(PublicLotTraceDto dto, Lot lot)
    {
        var farmerQuery = (await _farmerRepository.GetQueryableAsync())
            .Where(x => x.Id == lot.FarmerId)
            .Select(x => new { x.ProvinceCode, x.DistrictCode });
        var farmer = await AsyncExecuter.FirstOrDefaultAsync(farmerQuery);
        if (farmer == null)
            return;

        if (!string.IsNullOrWhiteSpace(farmer.ProvinceCode) || !string.IsNullOrWhiteSpace(farmer.DistrictCode))
        {
            dto.Region = new PublicLotTraceRegionDto
            {
                ProvinceCode = farmer.ProvinceCode,
                DistrictCode = farmer.DistrictCode
            };
        }

        if (lot.GardenId == null)
            return;

        // Chỉ nhận vườn thuộc đúng nông dân của lô.
        var gardenQuery = (await _gardenRepository.GetQueryableAsync())
            .Where(x => x.Id == lot.GardenId.Value && x.FarmerId == lot.FarmerId)
            .Select(x => new { x.AreaHectare, x.BoundaryAreaHectare, HasBoundary = x.BoundaryGeoJson != null });
        var garden = await AsyncExecuter.FirstOrDefaultAsync(gardenQuery);
        if (garden == null)
            return;

        if (garden.BoundaryAreaHectare != null)
        {
            dto.GardenAreaHectare = garden.BoundaryAreaHectare;
            dto.GardenAreaSource = "measured";
        }
        else if (garden.AreaHectare != null)
        {
            dto.GardenAreaHectare = garden.AreaHectare;
            dto.GardenAreaSource = "declared";
        }
        dto.HasBoundary = garden.HasBoundary;
    }
}
