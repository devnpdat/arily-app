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

    /// <summary>Đặt hoặc xoá tự khai không chuyển đổi rừng sau 31/12/2020 của vườn (P3-03).</summary>
    Task<FarmerGardenDto> SetDeforestationDeclarationAsync(Guid id, SetDeforestationDeclarationDto input);

    /// <summary>Danh sách vườn toàn tenant, lọc theo chứng nhận còn hạn hôm nay và/hoặc có mã vùng trồng.</summary>
    Task<PagedResultDto<FarmerGardenDto>> GetFilteredListAsync(GetFarmerGardensInput input);

    /// <summary>Vườn Active thiếu điểm (Lat hoặc Lng null) hoặc thiếu ranh giới.</summary>
    Task<PagedResultDto<MissingLocationGardenDto>> GetMissingLocationListAsync(GetMissingLocationGardensInput input);

    /// <summary>CSV UTF-8 có BOM của danh sách vườn thiếu toạ độ (bỏ qua phân trang, tối đa 5000 dòng).</summary>
    Task<IRemoteStreamContent> ExportMissingLocationCsvAsync(GetMissingLocationGardensInput input);
}
