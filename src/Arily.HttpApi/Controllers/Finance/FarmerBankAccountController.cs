using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.Finance.FarmerBankAccounts;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Arily.Controllers.Finance;

[ApiController]
[Route("api/app/farmer-bank-accounts")]
[Authorize(ArilyPermissions.FarmerBankAccounts.Default)]
public class FarmerBankAccountController : ArilyController
{
    private readonly IFarmerBankAccountAppService _appService;
    private readonly ILogger<FarmerBankAccountController> _logger;

    public FarmerBankAccountController(
        IFarmerBankAccountAppService appService,
        ILogger<FarmerBankAccountController> logger)
    {
        _appService = appService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<List<FarmerBankAccountDto>> GetListAsync([FromQuery] Guid farmerId)
    {
        _logger.LogInformation("GetFarmerBankAccounts: farmerId={FarmerId}", farmerId);
        return await _appService.GetListAsync(farmerId);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.FarmerBankAccounts.Manage)]
    public async Task<FarmerBankAccountDto> CreateAsync([FromBody] CreateFarmerBankAccountDto input)
    {
        // Không log số tài khoản.
        _logger.LogInformation("CreateFarmerBankAccount: farmerId={FarmerId}", input.FarmerId);
        return await _appService.CreateAsync(input);
    }

    [HttpPut("{id:guid}")]
    [Authorize(ArilyPermissions.FarmerBankAccounts.Manage)]
    public async Task<FarmerBankAccountDto> UpdateAsync(Guid id, [FromBody] UpdateFarmerBankAccountDto input)
    {
        _logger.LogInformation("UpdateFarmerBankAccount: id={Id}", id);
        return await _appService.UpdateAsync(id, input);
    }

    [HttpPost("{id:guid}/set-default")]
    [Authorize(ArilyPermissions.FarmerBankAccounts.Manage)]
    public async Task<FarmerBankAccountDto> SetDefaultAsync(Guid id)
    {
        _logger.LogInformation("SetDefaultFarmerBankAccount: id={Id}", id);
        return await _appService.SetDefaultAsync(id);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.FarmerBankAccounts.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteFarmerBankAccount: id={Id}", id);
        await _appService.DeleteAsync(id);
    }
}
