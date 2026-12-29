using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Arily.Inventory.Lots;

public interface ILotAppService : IApplicationService
{
    Task<LotDto> GetAsync(Guid id);
    Task<PagedResultDto<LotDto>> GetListAsync(GetLotListInput input);
    Task<LotDto> CreateAsync(CreateLotDto input);

    /// <summary>Sửa mã vùng trồng, mã cơ sở đóng gói, ngày thu hoạch, thị trường đích của lô.</summary>
    Task<LotDto> UpdateOriginAsync(Guid id, UpdateLotOriginDto input);
    Task DeleteAsync(Guid id);

    /// <summary>Kiểm tra độ đủ dữ liệu hồ sơ địa lý EUDR của lô: danh sách vấn đề Blocker/Warning (P3-03).</summary>
    Task<EudrReadinessDto> GetEudrReadinessAsync(Guid id);

    /// <summary>GeoJSON FeatureCollection hồ sơ địa lý EUDR của lô. Lô còn Blocker vẫn xuất, kèm readiness = NOT_READY.</summary>
    Task<IRemoteStreamContent> GetEudrGeoJsonAsync(Guid id);

    /// <summary>Lô DestinationMarket = EU còn Blocker. Tính hoàn toàn trên DB; MaxResultCount tối đa 100.</summary>
    Task<PagedResultDto<LotDto>> GetEudrNotReadyListAsync(GetEudrNotReadyLotsInput input);
}
