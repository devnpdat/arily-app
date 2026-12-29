using System;
using System.Threading.Tasks;
using Arily.Finance.FarmerPayments;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Finance;

[ApiController]
[Route("api/app/farmer-payments")]
[Authorize(ArilyPermissions.FarmerPayments.Default)]
public class FarmerPaymentController : ArilyController
{
    private readonly IFarmerPaymentAppService _farmerPaymentAppService;
    private readonly ILogger<FarmerPaymentController> _logger;

    public FarmerPaymentController(
        IFarmerPaymentAppService farmerPaymentAppService,
        ILogger<FarmerPaymentController> logger)
    {
        _farmerPaymentAppService = farmerPaymentAppService;
        _logger = logger;
    }

    [HttpGet("{id:guid}")]
    [Authorize(ArilyPermissions.FarmerPayments.Default)]
    public async Task<FarmerPaymentDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetFarmerPayment: id={Id}", id);
        return await _farmerPaymentAppService.GetAsync(id);
    }

    [HttpGet]
    [Authorize(ArilyPermissions.FarmerPayments.Default)]
    public async Task<PagedResultDto<FarmerPaymentDto>> GetListAsync([FromQuery] GetFarmerPaymentListInput input)
    {
        _logger.LogInformation("GetFarmerPaymentList: farmerId={FarmerId}", input.FarmerId);
        return await _farmerPaymentAppService.GetListAsync(input);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.FarmerPayments.Create)]
    public async Task<FarmerPaymentDto> CreateAsync([FromBody] CreateFarmerPaymentDto input)
    {
        _logger.LogInformation("CreateFarmerPayment: farmerId={FarmerId} purchaseOrderId={PurchaseOrderId} amount={Amount}",
            input.FarmerId, input.PurchaseOrderId, input.Amount);
        return await _farmerPaymentAppService.CreateAsync(input);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.FarmerPayments.Delete)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteFarmerPayment: id={Id}", id);
        await _farmerPaymentAppService.DeleteAsync(id);
    }
}
