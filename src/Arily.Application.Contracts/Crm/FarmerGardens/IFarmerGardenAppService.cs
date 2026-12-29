using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Arily.Crm.FarmerGardens;

public interface IFarmerGardenAppService : IApplicationService
{
    Task<FarmerGardenDto> GetAsync(Guid farmerId, Guid id);
    Task<ListResultDto<FarmerGardenDto>> GetListAsync(Guid farmerId);
    Task<FarmerGardenDto> CreateAsync(Guid farmerId, CreateUpdateFarmerGardenDto input);
    Task<FarmerGardenDto> UpdateAsync(Guid farmerId, Guid id, CreateUpdateFarmerGardenDto input);
    Task DeleteAsync(Guid farmerId, Guid id);

    /// <summary>Vườn Active thiếu điểm (Lat hoặc Lng null) hoặc thiếu ranh giới.</summary>
    Task<PagedResultDto<MissingLocationGardenDto>> GetMissingLocationListAsync(GetMissingLocationGardensInput input);

    /// <summary>CSV UTF-8 có BOM của danh sách vườn thiếu toạ độ (bỏ qua phân trang, tối đa 5000 dòng).</summary>
    Task<IRemoteStreamContent> ExportMissingLocationCsvAsync(GetMissingLocationGardensInput input);
}
