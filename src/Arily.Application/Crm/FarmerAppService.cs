using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm.Farmers;
using Arily.Permissions;
using Arily.Privacy;
using Arily.Redis;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Domain.Repositories;

namespace Arily.Crm;

public class FarmerAppService : ArilyAppService, IFarmerAppService
{
    private readonly IRepository<Farmer, Guid> _repository;
    private readonly IRedisService _redis;

    public FarmerAppService(
        IRepository<Farmer, Guid> repository,
        IRedisService redis)
    {
        _repository = repository;
        _redis = redis;
    }

    public async Task<FarmerDto> GetAsync(Guid id)
    {
        var key = RedisKeys.Farmer(CurrentTenant.Id, id);
        var cached = await _redis.StringGetAsync<FarmerDto>(key);
        if (cached != null) return await MaskPhoneAsync(cached);

        var entity = await _repository.GetAsync(id);
        var dto = ObjectMapper.Map<Farmer, FarmerDto>(entity);
        await _redis.StringSetAsync(key, dto, RedisTtl.PersonalData);
        return await MaskPhoneAsync(dto);
    }

    /// <summary>
    /// Che SĐT khi người gọi không có quyền Arily.Pii.ViewFullPhone (P1-09). Che trên bản sao, vì DTO gốc đang nằm trong cache Redis
    /// (hoặc cache in-memory) và phải giữ SĐT đầy đủ cho người có quyền.
    /// </summary>
    private async Task<FarmerDto> MaskPhoneAsync(FarmerDto dto)
    {
        if (await AuthorizationService.IsGrantedAsync(ArilyPermissions.Pii.ViewFullPhone))
            return dto;
        return CopyWithMaskedPhone(dto);
    }

    private static FarmerDto CopyWithMaskedPhone(FarmerDto s) => new()
    {
        Id = s.Id,
        CreationTime = s.CreationTime,
        CreatorId = s.CreatorId,
        LastModificationTime = s.LastModificationTime,
        LastModifierId = s.LastModifierId,
        IsDeleted = s.IsDeleted,
        DeleterId = s.DeleterId,
        DeletionTime = s.DeletionTime,
        Code = s.Code,
        FullName = s.FullName,
        NickName = s.NickName,
        PhoneNumber = PiiMasker.MaskPhone(s.PhoneNumber)!,
        ProvinceCode = s.ProvinceCode,
        DistrictCode = s.DistrictCode,
        WardCode = s.WardCode,
        Address = s.Address,
        Latitude = s.Latitude,
        Longitude = s.Longitude,
        ReputationScore = s.ReputationScore,
        Note = s.Note,
        Status = s.Status
    };

    public async Task<PagedResultDto<FarmerDto>> GetListAsync(GetFarmerListInput input)
    {
        var hashKey = RedisKeys.FarmerList(CurrentTenant.Id);
        var allItems = await _redis.HashGetAllAsync<FarmerDto>(hashKey);

        if (allItems == null)
        {
            var entities = (await _repository.GetQueryableAsync()).OrderBy(x => x.FullName).ToList();
            allItems = ObjectMapper.Map<List<Farmer>, List<FarmerDto>>(entities);
            var entries = allItems.Select(x => (x.Id.ToString(), x)).ToList();
            await _redis.HashLoadAsync(hashKey, entries, RedisTtl.PersonalData);
        }

        var filtered = allItems.AsEnumerable();
        if (!input.Filter.IsNullOrWhiteSpace())
        {
            if (PiiPhone.LooksLikePhone(input.Filter))
            {
                // P1-11: lọc theo SĐT là khớp chính xác (so blind index của SĐT đã chuẩn hoá), không còn Contains.
                var wantedHash = PiiPhone.ComputeHash(input.Filter);
                filtered = filtered.Where(x => wantedHash != null && PiiPhone.ComputeHash(x.PhoneNumber) == wantedHash);
            }
            else
            {
                filtered = filtered.Where(x =>
                    x.FullName.Contains(input.Filter!) ||
                    x.Code.Contains(input.Filter!) ||
                    (x.NickName != null && x.NickName.Contains(input.Filter!)));
            }
        }
        if (input.Status.HasValue)
            filtered = filtered.Where(x => x.Status == input.Status!.Value);
        if (!input.ProvinceCode.IsNullOrWhiteSpace())
            filtered = filtered.Where(x => x.ProvinceCode == input.ProvinceCode);

        var result = filtered.OrderBy(x => x.FullName).ToList();
        var page = result.Skip(input.SkipCount).Take(input.MaxResultCount).ToList();
        if (!await AuthorizationService.IsGrantedAsync(ArilyPermissions.Pii.ViewFullPhone))
            page = page.Select(CopyWithMaskedPhone).ToList();
        return new PagedResultDto<FarmerDto>(result.Count, page);
    }

    public async Task<FarmerDto> CreateAsync(CreateUpdateFarmerDto input)
    {
        var code = input.Code;
        if (string.IsNullOrWhiteSpace(code))
        {
            code = await LazyServiceProvider.LazyGetRequiredService<Arily.Documents.DocumentNumberGenerator>()
                .NextAsync("ND", CodeExistsAsync);
        }

        var entity = new Farmer(GuidGenerator.Create(), CurrentTenant.Id, code, input.FullName, input.PhoneNumber)
        {
            NickName = input.NickName,
            ProvinceCode = input.ProvinceCode,
            DistrictCode = input.DistrictCode,
            WardCode = input.WardCode,
            Address = input.Address,
            Latitude = input.Latitude,
            Longitude = input.Longitude,
            Note = input.Note,
            Status = input.Status,
            ClientRequestId = input.ClientRequestId
        };
        await _repository.InsertAsync(entity);
        var dto = ObjectMapper.Map<Farmer, FarmerDto>(entity);

        await _redis.StringSetAsync(RedisKeys.Farmer(CurrentTenant.Id, entity.Id), dto, RedisTtl.PersonalData);
        await _redis.HashSetAsync(RedisKeys.FarmerList(CurrentTenant.Id), entity.Id.ToString(), dto, RedisTtl.PersonalData);
        return await MaskPhoneAsync(dto);
    }

    /// <summary>Kiểm mã đã dùng chưa, tính cả bản ghi xoá mềm vì unique index (TenantId, Code) vẫn giữ chúng.</summary>
    private async Task<bool> CodeExistsAsync(string code)
    {
        using (DataFilter.Disable<ISoftDelete>())
        {
            var query = await _repository.GetQueryableAsync();
            return await AsyncExecuter.AnyAsync(query.Where(x => x.Code == code));
        }
    }

    public async Task<FarmerDto> UpdateAsync(Guid id, CreateUpdateFarmerDto input)
    {
        var entity = await _repository.GetAsync(id);
        if (entity.IsAnonymized)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerAnonymizedCannotUpdate);
        if (!string.IsNullOrWhiteSpace(input.Code))
            entity.Code = input.Code;
        entity.FullName = input.FullName;
        entity.NickName = input.NickName;
        entity.PhoneNumber = input.PhoneNumber;
        entity.ProvinceCode = input.ProvinceCode;
        entity.DistrictCode = input.DistrictCode;
        entity.WardCode = input.WardCode;
        entity.Address = input.Address;
        entity.Latitude = input.Latitude;
        entity.Longitude = input.Longitude;
        entity.Note = input.Note;
        entity.Status = input.Status;
        await _repository.UpdateAsync(entity);
        var dto = ObjectMapper.Map<Farmer, FarmerDto>(entity);

        await _redis.StringSetAsync(RedisKeys.Farmer(CurrentTenant.Id, id), dto, RedisTtl.PersonalData);
        await _redis.HashSetAsync(RedisKeys.FarmerList(CurrentTenant.Id), id.ToString(), dto, RedisTtl.PersonalData);
        return await MaskPhoneAsync(dto);
    }

    public async Task DeleteAsync(Guid id)
    {
        await _repository.DeleteAsync(id);
        await _redis.KeyDeleteAsync(RedisKeys.Farmer(CurrentTenant.Id, id));
        await _redis.HashDeleteAsync(RedisKeys.FarmerList(CurrentTenant.Id), id.ToString());
    }
}
