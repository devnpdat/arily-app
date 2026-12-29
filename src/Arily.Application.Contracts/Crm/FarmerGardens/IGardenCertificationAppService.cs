using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Crm.FarmerGardens;

public interface IGardenCertificationAppService : IApplicationService
{
    Task<ListResultDto<GardenCertificationDto>> GetListAsync(Guid gardenId);
    Task<GardenCertificationDto> CreateAsync(Guid gardenId, CreateUpdateGardenCertificationDto input);
    Task<GardenCertificationDto> UpdateAsync(Guid id, CreateUpdateGardenCertificationDto input);
    Task DeleteAsync(Guid id);

    /// <summary>
    /// Chứng nhận còn hạn nhưng hết hạn trong withinDays ngày tới (1..365), cộng chứng nhận đã hết hạn trong 30 ngày qua.
    /// "Hôm nay" theo giờ Việt Nam.
    /// </summary>
    Task<ListResultDto<ExpiringGardenCertificationDto>> GetExpiringAsync(int withinDays);
}
