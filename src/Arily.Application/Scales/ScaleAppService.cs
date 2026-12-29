using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Scales;

[RemoteService(IsEnabled = false)]
public class ScaleAppService : ArilyAppService, IScaleAppService
{
    private readonly IRepository<Scale, Guid> _scaleRepository;

    public ScaleAppService(IRepository<Scale, Guid> scaleRepository)
    {
        _scaleRepository = scaleRepository;
    }

    public async Task<ScaleDto> GetAsync(Guid id)
    {
        var scale = await _scaleRepository.GetAsync(id);
        return ToDto(scale);
    }

    public async Task<PagedResultDto<ScaleDto>> GetListAsync(GetScaleListInput input)
    {
        var query = (await _scaleRepository.GetQueryableAsync())
            .WhereIf(input.IsActive.HasValue, x => x.IsActive == input.IsActive!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);

        var items = await AsyncExecuter.ToListAsync(
            query
                .OrderBy(x => x.Code)
                .ThenBy(x => x.Id)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<ScaleDto>(totalCount, items.Select(ToDto).ToList());
    }

    public async Task<ScaleDto> CreateAsync(CreateScaleDto input)
    {
        var code = (input.Code ?? string.Empty).Trim();

        // Kiểm tra trùng ở tầng ứng dụng để báo lỗi rõ ràng (kể cả tenant null, nơi unique index không chặn được).
        // Index unique có filter IsDeleted = false vẫn là chốt chặn cuối khi hai request chạy cùng lúc.
        var query = await _scaleRepository.GetQueryableAsync();
        if (await AsyncExecuter.AnyAsync(query.Where(x => x.Code == code)))
            throw new BusinessException(ArilyDomainErrorCodes.ScaleCodeAlreadyExists);

        var scale = new Scale(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            code,
            input.Name,
            input.SerialNumber,
            input.MaxCapacityKg,
            input.DivisionKg,
            input.VerificationCertificateNo,
            input.VerifiedAt,
            input.VerificationExpiresAt);

        await _scaleRepository.InsertAsync(scale);
        return ToDto(scale);
    }

    public async Task<ScaleDto> UpdateAsync(Guid id, UpdateScaleDto input)
    {
        var scale = await _scaleRepository.GetAsync(id);
        scale.Update(
            input.Name,
            input.SerialNumber,
            input.MaxCapacityKg,
            input.DivisionKg,
            input.VerificationCertificateNo,
            input.VerifiedAt,
            input.VerificationExpiresAt);

        await _scaleRepository.UpdateAsync(scale);
        return ToDto(scale);
    }

    public async Task<ScaleDto> DeactivateAsync(Guid id)
    {
        var scale = await _scaleRepository.GetAsync(id);
        scale.Deactivate();
        await _scaleRepository.UpdateAsync(scale);
        return ToDto(scale);
    }

    private ScaleDto ToDto(Scale scale)
    {
        var dto = ObjectMapper.Map<Scale, ScaleDto>(scale);
        dto.VerificationStatus = scale.GetVerificationStatus(Scale.ToVietnamDate(Clock.Now.ToUniversalTime()));
        return dto;
    }
}
