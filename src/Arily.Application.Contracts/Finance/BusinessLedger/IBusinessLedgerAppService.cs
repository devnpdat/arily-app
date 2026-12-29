using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Arily.Finance.BusinessLedger;

public interface IBusinessLedgerAppService : IApplicationService
{
    /// <summary>
    /// Sổ doanh thu/chi phí theo tháng. Ngày theo giờ VN; mặc định từ 1/1 năm của "to" đến hôm nay; tối đa 366 ngày.
    /// </summary>
    Task<BusinessLedgerSummaryDto> GetSummaryAsync(DateOnly? from, DateOnly? to);

    /// <summary>CSV UTF-8 có BOM, mỗi dòng một chứng từ (bán, mua, chi phí), tối đa 10000 dòng. Không có SĐT, địa chỉ.</summary>
    Task<IRemoteStreamContent> ExportCsvAsync(DateOnly? from, DateOnly? to);
}
