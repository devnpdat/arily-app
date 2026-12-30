using System;
using System.Threading.Tasks;
using Arily.EInvoicing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.EInvoicing;

[ApiController]
[Authorize]
[Route("api/app/e-invoices")]
public class EInvoicesController : ArilyController
{
    private readonly IEInvoiceAppService _appService;
    private readonly ILogger<EInvoicesController> _logger;

    public EInvoicesController(
        IEInvoiceAppService appService,
        ILogger<EInvoicesController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    // Route tĩnh đặt trước "{id}".
    [HttpGet("seller-settings")]
    public async Task<EInvoiceSellerSettingsDto> GetSellerSettingsAsync()
    {
        _logger.LogInformation("GetEInvoiceSellerSettings");
        return await _appService.GetSellerSettingsAsync();
    }

    [HttpPut("seller-settings")]
    public async Task<EInvoiceSellerSettingsDto> UpdateSellerSettingsAsync([FromBody] EInvoiceSellerSettingsDto input)
    {
        _logger.LogInformation("UpdateEInvoiceSellerSettings");
        return await _appService.UpdateSellerSettingsAsync(input);
    }

    [HttpGet("{id:guid}")]
    public async Task<EInvoiceDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetEInvoice: id={Id}", id);
        return await _appService.GetAsync(id);
    }

    [HttpGet]
    public async Task<PagedResultDto<EInvoiceDto>> GetListAsync([FromQuery] GetEInvoiceListInput input)
    {
        _logger.LogInformation("GetEInvoiceList: salesOrderId={SalesOrderId} status={Status}",
            input.SalesOrderId, input.Status);
        return await _appService.GetListAsync(input);
    }

    [HttpPost("issue/{salesOrderId:guid}")]
    public async Task<EInvoiceDto> RequestIssueAsync(Guid salesOrderId)
    {
        _logger.LogInformation("RequestIssueEInvoice: salesOrderId={SalesOrderId}", salesOrderId);
        return await _appService.RequestIssueAsync(salesOrderId);
    }

    [HttpPost("{id:guid}/retry")]
    public async Task<EInvoiceDto> RetryAsync(Guid id)
    {
        _logger.LogInformation("RetryEInvoice: id={Id}", id);
        return await _appService.RetryAsync(id);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<EInvoiceDto> CancelAsync(Guid id, [FromBody] CancelEInvoiceInput input)
    {
        _logger.LogInformation("CancelEInvoice: id={Id}", id);
        return await _appService.CancelAsync(id, input);
    }
}
