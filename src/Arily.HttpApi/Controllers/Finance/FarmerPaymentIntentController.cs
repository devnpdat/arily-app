using System;
using System.Threading.Tasks;
using Arily.Finance.FarmerPaymentIntents;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.Finance;

[ApiController]
[Route("api/app/farmer-payment-intents")]
[Authorize(ArilyPermissions.FarmerPaymentIntents.Default)]
public class FarmerPaymentIntentController : ArilyController
{
    private readonly IFarmerPaymentIntentAppService _appService;
    private readonly ILogger<FarmerPaymentIntentController> _logger;

    public FarmerPaymentIntentController(
        IFarmerPaymentIntentAppService appService,
        ILogger<FarmerPaymentIntentController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpPost]
    [Authorize(ArilyPermissions.FarmerPaymentIntents.Create)]
    public async Task<FarmerPaymentIntentDto> CreateAsync([FromBody] CreateFarmerPaymentIntentDto input)
    {
        _logger.LogInformation("CreateFarmerPaymentIntent: farmerId={FarmerId} amount={Amount}", input.FarmerId, input.Amount);
        return await _appService.CreateAsync(input);
    }

    [HttpGet("{id:guid}")]
    public async Task<FarmerPaymentIntentDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetFarmerPaymentIntent: id={Id}", id);
        return await _appService.GetAsync(id);
    }

    [HttpGet("{id:guid}/qr")]
    [Authorize(ArilyPermissions.FarmerPaymentIntents.Create)]
    public async Task<FarmerPaymentIntentQrDto> GetQrAsync(Guid id)
    {
        _logger.LogInformation("GetFarmerPaymentIntentQr: id={Id}", id);
        return await _appService.GetQrAsync(id);
    }

    [HttpPost("{id:guid}/confirm")]
    [Authorize(ArilyPermissions.FarmerPaymentIntents.Confirm)]
    public async Task<FarmerPaymentIntentDto> ConfirmAsync(Guid id, [FromBody] ConfirmFarmerPaymentIntentDto input)
    {
        _logger.LogInformation("ConfirmFarmerPaymentIntent: id={Id}", id);
        return await _appService.ConfirmAsync(id, input);
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(ArilyPermissions.FarmerPaymentIntents.Cancel)]
    public async Task<FarmerPaymentIntentDto> CancelAsync(Guid id)
    {
        _logger.LogInformation("CancelFarmerPaymentIntent: id={Id}", id);
        return await _appService.CancelAsync(id);
    }

    [HttpGet("{id:guid}/receipt")]
    public async Task<PaymentReceiptDto> GetReceiptAsync(Guid id)
    {
        _logger.LogInformation("GetFarmerPaymentReceipt: id={Id}", id);
        return await _appService.GetReceiptAsync(id);
    }
}
