using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm.FarmerGardens;
using Arily.Enums;
using Arily.Redis;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;

namespace Arily.Crm;

[RemoteService(IsEnabled = false)]
public class FarmerGardenAppService : ArilyAppService, IFarmerGardenAppService
{
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<GardenCertification, Guid> _certificationRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRedisService _redis;

    public FarmerGardenAppService(
        IRepository<FarmerGarden, Guid> gardenRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<GardenCertification, Guid> certificationRepository,
        IRepository<ProductCategory, Guid> categoryRepository,
        IRedisService redis)
    {
        _categoryRepository = categoryRepository;
        _certificationRepository = certificationRepository;
        _gardenRepository = gardenRepository;
        _farmerRepository = farmerRepository;
        _redis = redis;
    }

    public async Task<FarmerGardenDto> GetAsync(Guid farmerId, Guid id)
    {
        var key = RedisKeys.FarmerGarden(CurrentTenant.Id, id);
        var cached = await _redis.StringGetAsync<FarmerGardenDto>(key);
        if (cached != null) return cached;

        var entity = await _gardenRepository.GetAsync(x => x.Id == id && x.FarmerId == farmerId);
        var dto = ObjectMapper.Map<FarmerGarden, FarmerGardenDto>(entity);
        await _redis.StringSetAsync(key, dto, RedisTtl.MasterData);
        return dto;
    }

    public async Task<ListResultDto<FarmerGardenDto>> GetListAsync(Guid farmerId)
    {
        var hashKey = RedisKeys.FarmerGardenList(CurrentTenant.Id, farmerId);
        var allItems = await _redis.HashGetAllAsync<FarmerGardenDto>(hashKey);

        if (allItems == null)
        {
            var entities = (await _gardenRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.GardenName)
                .ToList();
            allItems = ObjectMapper.Map<List<FarmerGarden>, List<FarmerGardenDto>>(entities);
            var entries = allItems.Select(x => (x.Id.ToString(), x)).ToList();
            await _redis.HashLoadAsync(hashKey, entries, RedisTtl.MasterData);
        }

        return new ListResultDto<FarmerGardenDto>(allItems.OrderBy(x => x.GardenName).ToList());
    }

    public async Task<FarmerGardenDto> CreateAsync(Guid farmerId, CreateUpdateFarmerGardenDto input)
    {
        await _farmerRepository.GetAsync(farmerId);

        var entity = new FarmerGarden(
            GuidGenerator.Create(), CurrentTenant.Id,
            farmerId, input.ProductCategoryId, input.GardenName)
        {
            AreaHectare = input.AreaHectare,
            EstimatedYieldKg = input.EstimatedYieldKg,
            Latitude = input.Latitude,
            Longitude = input.Longitude,
            Address = input.Address,
            Note = input.Note,
            Status = input.Status
        };
        entity.SetBoundary(input.BoundaryGeoJson);
        entity.SetGrowingAreaCode(input.GrowingAreaCode);
        await _gardenRepository.InsertAsync(entity);
        var dto = ObjectMapper.Map<FarmerGarden, FarmerGardenDto>(entity);

        await _redis.StringSetAsync(RedisKeys.FarmerGarden(CurrentTenant.Id, entity.Id), dto, RedisTtl.MasterData);
        await _redis.HashSetAsync(RedisKeys.FarmerGardenList(CurrentTenant.Id, farmerId), entity.Id.ToString(), dto, RedisTtl.MasterData);
        return dto;
    }

    public async Task<FarmerGardenDto> UpdateAsync(Guid farmerId, Guid id, CreateUpdateFarmerGardenDto input)
    {
        var entity = await _gardenRepository.GetAsync(x => x.Id == id && x.FarmerId == farmerId);
        entity.ProductCategoryId = input.ProductCategoryId;
        entity.GardenName = input.GardenName;
        entity.AreaHectare = input.AreaHectare;
        entity.EstimatedYieldKg = input.EstimatedYieldKg;
        entity.Latitude = input.Latitude;
        entity.Longitude = input.Longitude;
        entity.Address = input.Address;
        entity.Note = input.Note;
        entity.Status = input.Status;
        // BoundaryGeoJson null/rỗng = giữ nguyên ranh giới đã đo; chỉ ClearBoundary=true mới xoá (ưu tiên hơn BoundaryGeoJson).
        if (input.ClearBoundary)
            entity.SetBoundary(null);
        else if (!string.IsNullOrWhiteSpace(input.BoundaryGeoJson))
            entity.SetBoundary(input.BoundaryGeoJson);
        // GrowingAreaCode null/rỗng = giữ nguyên; chỉ ClearGrowingAreaCode=true mới xoá (ưu tiên hơn GrowingAreaCode).
        if (input.ClearGrowingAreaCode)
            entity.SetGrowingAreaCode(null);
        else if (!string.IsNullOrWhiteSpace(input.GrowingAreaCode))
            entity.SetGrowingAreaCode(input.GrowingAreaCode);
        await _gardenRepository.UpdateAsync(entity);
        var dto = ObjectMapper.Map<FarmerGarden, FarmerGardenDto>(entity);

        await _redis.StringSetAsync(RedisKeys.FarmerGarden(CurrentTenant.Id, id), dto, RedisTtl.MasterData);
        await _redis.HashSetAsync(RedisKeys.FarmerGardenList(CurrentTenant.Id, farmerId), id.ToString(), dto, RedisTtl.MasterData);
        return dto;
    }

    public async Task<FarmerGardenDto> SetDeforestationDeclarationAsync(Guid id, SetDeforestationDeclarationDto input)
    {
        var entity = await _gardenRepository.GetAsync(id);
        if (input.Clear)
        {
            entity.ClearDeforestationDeclaration();
        }
        else
        {
            if (!input.Source.HasValue)
                throw new BusinessException(ArilyDomainErrorCodes.DeforestationSourceInvalid);
            entity.SetDeforestationDeclaration(input.Source.Value, input.EvidenceRef, input.DeclaredAt, Clock.Now);
        }
        await _gardenRepository.UpdateAsync(entity);
        var dto = ObjectMapper.Map<FarmerGarden, FarmerGardenDto>(entity);

        await _redis.StringSetAsync(RedisKeys.FarmerGarden(CurrentTenant.Id, id), dto, RedisTtl.MasterData);
        await _redis.HashSetAsync(RedisKeys.FarmerGardenList(CurrentTenant.Id, entity.FarmerId), id.ToString(), dto, RedisTtl.MasterData);
        return dto;
    }

    public async Task<PagedResultDto<FarmerGardenDto>> GetFilteredListAsync(GetFarmerGardensInput input)
    {
        var query = await _gardenRepository.GetQueryableAsync();

        if (input.HasGrowingAreaCode.HasValue)
        {
            query = input.HasGrowingAreaCode.Value
                ? query.Where(g => g.GrowingAreaCode != null)
                : query.Where(g => g.GrowingAreaCode == null);
        }

        if (input.CertificationType.HasValue)
        {
            var type = input.CertificationType.Value;
            var today = VietnamDate.Today(Clock.Now);
            var certs = await _certificationRepository.GetQueryableAsync();
            // Còn hạn hôm nay: ExpiryDate >= today (ngày hết hạn là ngày cuối còn hiệu lực).
            query = query.Where(g => certs.Any(c => c.FarmerGardenId == g.Id && c.Type == type && c.ExpiryDate >= today));
        }

        var total = await AsyncExecuter.CountAsync(query);
        var rows = await AsyncExecuter.ToListAsync(
            query.OrderBy(g => g.GardenName).ThenBy(g => g.Id).Skip(input.SkipCount).Take(input.MaxResultCount));
        return new PagedResultDto<FarmerGardenDto>(total, ObjectMapper.Map<List<FarmerGarden>, List<FarmerGardenDto>>(rows));
    }

    public async Task<PagedResultDto<MissingLocationGardenDto>> GetMissingLocationListAsync(GetMissingLocationGardensInput input)
    {
        var query = await BuildMissingLocationQueryAsync(input.ProductCategoryId);
        var total = await AsyncExecuter.CountAsync(query);
        var rows = await AsyncExecuter.ToListAsync(query.Skip(input.SkipCount).Take(input.MaxResultCount));
        return new PagedResultDto<MissingLocationGardenDto>(total, rows);
    }

    public async Task<IRemoteStreamContent> ExportMissingLocationCsvAsync(GetMissingLocationGardensInput input)
    {
        var query = await BuildMissingLocationQueryAsync(input.ProductCategoryId);
        var rows = await AsyncExecuter.ToListAsync(query.Take(MaxExportRows));

        // Một query gộp lấy tên danh mục cho mọi dòng (không N+1); không tìm thấy thì để trống.
        var categoryIds = rows.Select(r => r.ProductCategoryId).Distinct().ToList();
        var categoryNames = categoryIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await AsyncExecuter.ToListAsync(
                    (await _categoryRepository.GetQueryableAsync())
                    .Where(c => categoryIds.Contains(c.Id))
                    .Select(c => new { c.Id, c.Name })))
                .ToDictionary(c => c.Id, c => c.Name);

        var sb = new StringBuilder();
        sb.Append(string.Join(",", "Mã nông dân", "Tên nông dân", "Tên vườn", "Danh mục", "Có điểm", "Có ranh giới")).Append("\r\n");
        foreach (var r in rows)
        {
            sb.Append(string.Join(",",
                CsvCell(r.FarmerCode),
                CsvCell(r.FarmerName),
                CsvCell(r.GardenName),
                CsvCell(categoryNames.TryGetValue(r.ProductCategoryId, out var categoryName) ? categoryName : null),
                CsvCell(r.HasPoint ? "Có" : "Chưa"),
                CsvCell(r.HasBoundary ? "Có" : "Chưa"))).Append("\r\n");
        }

        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var body = utf8Bom.GetBytes(sb.ToString());
        var bytes = new byte[3 + body.Length];
        utf8Bom.GetPreamble().CopyTo(bytes, 0);
        body.CopyTo(bytes, 3);

        var fileName = $"vuon-thieu-toa-do-{Clock.Now:yyyyMMdd}.csv";
        return new RemoteStreamContent(new MemoryStream(bytes), fileName, "text/csv");
    }

    private const int MaxExportRows = 5000;

    /// <summary>Escape CSV chuẩn (dấu phẩy, ngoặc kép, xuống dòng) và chặn CSV injection (= + - @, tab, CR đầu ô).</summary>
    private static string CsvCell(string? value)
    {
        var v = value ?? string.Empty;
        if (v.Length > 0 && (v[0] is '=' or '+' or '-' or '@' or '\t' or '\r'))
            v = "'" + v;
        if (v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            v = "\"" + v.Replace("\"", "\"\"") + "\"";
        return v;
    }

    private async Task<IQueryable<MissingLocationGardenDto>> BuildMissingLocationQueryAsync(Guid? productCategoryId)
    {
        var gardens = (await _gardenRepository.GetQueryableAsync())
            .Where(g => g.Status == CommonStatus.Active
                        && (g.Latitude == null || g.Longitude == null || g.BoundaryGeoJson == null));
        if (productCategoryId.HasValue)
        {
            var categoryId = productCategoryId.Value;
            gardens = gardens.Where(g => g.ProductCategoryId == categoryId);
        }

        var farmers = await _farmerRepository.GetQueryableAsync();
        return from g in gardens
               join f in farmers on g.FarmerId equals f.Id
               orderby g.GardenName, g.Id
               select new MissingLocationGardenDto
               {
                   GardenId = g.Id,
                   GardenName = g.GardenName,
                   FarmerId = f.Id,
                   FarmerCode = f.Code,
                   FarmerName = f.FullName,
                   ProductCategoryId = g.ProductCategoryId,
                   HasPoint = g.Latitude != null && g.Longitude != null,
                   HasBoundary = g.BoundaryGeoJson != null
               };
    }

    public async Task DeleteAsync(Guid farmerId, Guid id)
    {
        await _gardenRepository.DeleteAsync(x => x.Id == id && x.FarmerId == farmerId);
        await _redis.KeyDeleteAsync(RedisKeys.FarmerGarden(CurrentTenant.Id, id));
        await _redis.HashDeleteAsync(RedisKeys.FarmerGardenList(CurrentTenant.Id, farmerId), id.ToString());
    }
}
