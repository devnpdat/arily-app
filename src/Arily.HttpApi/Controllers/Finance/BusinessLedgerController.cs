using System;
using System.Threading.Tasks;
using Arily.Finance.BusinessLedger;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Content;

namespace Arily.Controllers.Finance;

[ApiController]
[Route("api/app/business-ledger")]
[Authorize(ArilyPermissions.BusinessLedger.Default)]
public class BusinessLedgerController : ArilyController
{
    private readonly IBusinessLedgerAppService _service;
    private readonly ILogger<BusinessLedgerController> _logger;

    public BusinessLedgerController(IBusinessLedgerAppService service, ILogger<BusinessLedgerController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet("summary")]
    public async Task<BusinessLedgerSummaryDto> GetSummaryAsync([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        _logger.LogInformation("GetBusinessLedgerSummary: from={From} to={To}", from, to);
        return await _service.GetSummaryAsync(from, to);
    }

    [HttpGet("export")]
    public async Task<IRemoteStreamContent> ExportAsync([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        _logger.LogInformation("ExportBusinessLedger: from={From} to={To}", from, to);
        return await _service.ExportCsvAsync(from, to);
    }
}
