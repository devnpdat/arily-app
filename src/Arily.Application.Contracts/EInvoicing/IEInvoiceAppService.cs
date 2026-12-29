using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.EInvoicing;

public interface IEInvoiceAppService : IApplicationService
{
    Task<EInvoiceDto> GetAsync(Guid id);
    Task<PagedResultDto<EInvoiceDto>> GetListAsync(GetEInvoiceListInput input);

    /// <summary>Xuất hoá đơn cho đơn bán. Gọi lại với cùng đơn trả hoá đơn cũ.</summary>
    Task<EInvoiceDto> RequestIssueAsync(Guid salesOrderId);

    /// <summary>Thử lại hoá đơn Failed (tối đa 5 lần).</summary>
    Task<EInvoiceDto> RetryAsync(Guid id);

    Task<EInvoiceDto> CancelAsync(Guid id, CancelEInvoiceInput input);
}
