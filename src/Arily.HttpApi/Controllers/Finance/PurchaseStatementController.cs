using System;
using System.Threading.Tasks;
using Arily.Finance.PurchaseStatements;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Content;

namespace Arily.Controllers.Finance;

[ApiController]
[Route("api/app/purchase-statements")]
[Authorize(ArilyPermissions.PurchaseStatements.Default)]
public class PurchaseStatementController : ArilyController
{
    private readonly IPurchaseStatementAppService _service;
    private readonly ILogger<PurchaseStatementController> _logger;

    public PurchaseStatementController(IPurchaseStatementAppService service, ILogger<PurchaseStatementController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet("{id:guid}")]
    public Task<PurchaseStatementDto> GetAsync(Guid id) => _service.GetAsync(id);

    [HttpGet]
    public Task<PagedResultDto<PurchaseStatementDto>> GetListAsync([FromQuery] GetPurchaseStatementListInput input)
        => _service.GetListAsync(input);

    [HttpPost]
    [Authorize(ArilyPermissions.PurchaseStatements.Create)]
    public async Task<PurchaseStatementDto> CreateAsync([FromBody] CreatePurchaseStatementDto input)
    {
        _logger.LogInformation("CreatePurchaseStatement: from={From} to={To}", input.PeriodFrom, input.PeriodTo);
        return await _service.CreateAsync(input);
    }

    [HttpPut("{id:guid}/regenerate")]
    [Authorize(ArilyPermissions.PurchaseStatements.Create)]
    public async Task<PurchaseStatementDto> RegenerateAsync(Guid id, [FromBody] CreatePurchaseStatementDto input)
    {
        _logger.LogInformation("RegeneratePurchaseStatement: id={Id}", id);
        return await _service.RegenerateAsync(id, input);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.PurchaseStatements.Create)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeletePurchaseStatement: id={Id}", id);
        await _service.DeleteAsync(id);
    }

    [HttpPost("{id:guid}/lock")]
    [Authorize(ArilyPermissions.PurchaseStatements.Lock)]
    public async Task<PurchaseStatementDto> LockAsync(Guid id)
    {
        _logger.LogInformation("LockPurchaseStatement: id={Id}", id);
        return await _service.LockAsync(id);
    }

    [HttpGet("{id:guid}/export-csv")]
    [Authorize(ArilyPermissions.PurchaseStatements.Export)]
    public Task<IRemoteStreamContent> ExportCsvAsync(Guid id) => _service.ExportCsvAsync(id);

    [HttpGet("{id:guid}/export-html")]
    [Authorize(ArilyPermissions.PurchaseStatements.Export)]
    public Task<IRemoteStreamContent> ExportHtmlAsync(
        Guid id, [FromQuery] string? buyerName, [FromQuery] string? buyerAddress, [FromQuery] string? buyerTaxCode)
        => _service.ExportHtmlAsync(id, new PurchaseStatementBuyerInfo
        {
            Name = buyerName,
            Address = buyerAddress,
            TaxCode = buyerTaxCode
        });
}
