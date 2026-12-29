using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm.FarmerGardens;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Crm;

[RemoteService(IsEnabled = false)]
public class GardenCertificationAppService : ArilyAppService, IGardenCertificationAppService
{
    public const int MinWithinDays = 1;
    public const int MaxWithinDays = 365;
    public const int ExpiredLookbackDays = 30;

    private readonly IRepository<GardenCertification, Guid> _certificationRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;

    public GardenCertificationAppService(
        IRepository<GardenCertification, Guid> certificationRepository,
        IRepository<FarmerGarden, Guid> gardenRepository)
    {
        _certificationRepository = certificationRepository;
        _gardenRepository = gardenRepository;
    }

    public async Task<ListResultDto<GardenCertificationDto>> GetListAsync(Guid gardenId)
    {
        await EnsureGardenAsync(gardenId);
        var query = (await _certificationRepository.GetQueryableAsync())
            .Where(c => c.FarmerGardenId == gardenId)
            .OrderBy(c => c.ExpiryDate).ThenBy(c => c.Id);
        var rows = await AsyncExecuter.ToListAsync(query);
        return new ListResultDto<GardenCertificationDto>(
            ObjectMapper.Map<List<GardenCertification>, List<GardenCertificationDto>>(rows));
    }

    public async Task<GardenCertificationDto> CreateAsync(Guid gardenId, CreateUpdateGardenCertificationDto input)
    {
        await EnsureGardenAsync(gardenId);
        var entity = new GardenCertification(GuidGenerator.Create(), CurrentTenant.Id, gardenId,
            input.Type, input.CertificateNo, input.IssuedBy, input.IssuedDate, input.ExpiryDate);
        await EnsureNotDuplicateAsync(entity.Id, gardenId, entity.Type, entity.CertificateNo);
        await _certificationRepository.InsertAsync(entity);
        return ObjectMapper.Map<GardenCertification, GardenCertificationDto>(entity);
    }

    public async Task<GardenCertificationDto> UpdateAsync(Guid id, CreateUpdateGardenCertificationDto input)
    {
        var entity = await GetOwnedAsync(id);
        entity.Update(input.Type, input.CertificateNo, input.IssuedBy, input.IssuedDate, input.ExpiryDate);
        await EnsureNotDuplicateAsync(entity.Id, entity.FarmerGardenId, entity.Type, entity.CertificateNo);
        await _certificationRepository.UpdateAsync(entity);
        return ObjectMapper.Map<GardenCertification, GardenCertificationDto>(entity);
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await GetOwnedAsync(id);
        await _certificationRepository.DeleteAsync(entity);
    }

    public async Task<ListResultDto<ExpiringGardenCertificationDto>> GetExpiringAsync(int withinDays)
    {
        if (withinDays < MinWithinDays || withinDays > MaxWithinDays)
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationWithinDaysInvalid);

        var today = VietnamDate.Today(Clock.Now);
        var windowStart = today.AddDays(-ExpiredLookbackDays);
        var windowEnd = today.AddDays(withinDays);

        var certs = await _certificationRepository.GetQueryableAsync();
        var gardens = await _gardenRepository.GetQueryableAsync();
        // Một query gộp; chỉ chọn các cột cần thiết, không lấy thông tin nông dân.
        var query = from c in certs
                    join g in gardens on c.FarmerGardenId equals g.Id
                    where c.ExpiryDate >= windowStart && c.ExpiryDate <= windowEnd
                    orderby c.ExpiryDate, g.GardenName, c.Id
                    select new
                    {
                        c.Id,
                        c.FarmerGardenId,
                        g.GardenName,
                        g.GrowingAreaCode,
                        c.Type,
                        c.CertificateNo,
                        c.ExpiryDate
                    };
        var rows = await AsyncExecuter.ToListAsync(query);

        var items = rows.Select(r => new ExpiringGardenCertificationDto
        {
            CertificationId = r.Id,
            FarmerGardenId = r.FarmerGardenId,
            GardenName = r.GardenName,
            GrowingAreaCode = r.GrowingAreaCode,
            Type = r.Type,
            CertificateNo = r.CertificateNo,
            ExpiryDate = r.ExpiryDate,
            DaysRemaining = r.ExpiryDate.DayNumber - today.DayNumber
        }).ToList();
        return new ListResultDto<ExpiringGardenCertificationDto>(items);
    }

    private async Task EnsureGardenAsync(Guid gardenId)
    {
        var query = (await _gardenRepository.GetQueryableAsync()).Where(g => g.Id == gardenId);
        if (!await AsyncExecuter.AnyAsync(query))
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationGardenNotFound);
    }

    private async Task<GardenCertification> GetOwnedAsync(Guid id)
    {
        var query = (await _certificationRepository.GetQueryableAsync()).Where(c => c.Id == id);
        var entity = await AsyncExecuter.FirstOrDefaultAsync(query);
        if (entity == null)
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationNotFound);
        return entity;
    }

    private async Task EnsureNotDuplicateAsync(Guid id, Guid gardenId, Enums.CertificationType type, string certificateNo)
    {
        var query = (await _certificationRepository.GetQueryableAsync())
            .Where(c => c.Id != id && c.FarmerGardenId == gardenId && c.Type == type && c.CertificateNo == certificateNo);
        if (await AsyncExecuter.AnyAsync(query))
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationDuplicate);
    }
}
