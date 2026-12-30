using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Arily.Finance.PurchaseStatements;

/// <summary>P2-02: bảng kê thu mua hàng hoá nông sản không có hoá đơn (mẫu 01/TNDN).</summary>
public interface IPurchaseStatementAppService : IApplicationService
{
    Task<PurchaseStatementDto> GetAsync(Guid id);

    Task<PagedResultDto<PurchaseStatementDto>> GetListAsync(GetPurchaseStatementListInput input);

    /// <summary>Tạo bản nháp từ các đơn Confirmed/Completed trong kỳ (giờ VN) chưa nằm trong bảng kê đã khoá.</summary>
    Task<PurchaseStatementDto> CreateAsync(CreatePurchaseStatementDto input);

    /// <summary>Chỉ khi Draft: đổi kỳ/địa điểm và lấy lại dòng từ đơn mua. Locked thì báo lỗi.</summary>
    Task<PurchaseStatementDto> RegenerateAsync(Guid id, CreatePurchaseStatementDto input);

    /// <summary>Chỉ khi Draft. Locked thì báo lỗi.</summary>
    Task DeleteAsync(Guid id);

    /// <summary>Draft → Locked. Sau khi khoá không sửa/xoá được và các đơn trong bảng kê không vào bảng kê khác.</summary>
    Task<PurchaseStatementDto> LockAsync(Guid id);

    /// <summary>CSV UTF-8 có BOM, chống CSV injection, có ghi chú "Bản nháp theo mẫu 01/TNDN, cần kế toán kiểm tra".</summary>
    Task<IRemoteStreamContent> ExportCsvAsync(Guid id);

    /// <summary>HTML in A4 theo bố cục 01/TNDN, mọi dữ liệu được HtmlEncode.</summary>
    Task<IRemoteStreamContent> ExportHtmlAsync(Guid id, PurchaseStatementBuyerInfo? buyer);
}
