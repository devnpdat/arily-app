using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.FeatureManagement;

namespace Arily.Controllers.Settings;

[ApiController]
[Route("api/app/features")]
[Authorize]
public class FeatureController : ArilyController
{
    private readonly IFeatureAppService _featureAppService;
    private readonly ILogger<FeatureController> _logger;

    public FeatureController(IFeatureAppService featureAppService, ILogger<FeatureController> logger)
    {
        _featureAppService = featureAppService;
        _logger = logger;
    }

    /// <summary>
    /// providerName: "T" (Tenant) | "E" (Edition)
    /// </summary>
    [HttpGet]
    public async Task<GetFeatureListResultDto> GetAsync([FromQuery] string providerName, [FromQuery] string? providerKey)
    {
        _logger.LogInformation("GetFeatures: providerName={ProviderName} providerKey={ProviderKey}", providerName, providerKey);
        return await _featureAppService.GetAsync(providerName, providerKey);
    }

    [HttpPut]
    [Authorize(Roles = "admin")]
    public async Task UpdateAsync([FromQuery] string providerName, [FromQuery] string? providerKey, [FromBody] UpdateFeaturesDto input)
    {
        EnsureHostOnly();
        _logger.LogInformation("UpdateFeatures: providerName={ProviderName} providerKey={ProviderKey}", providerName, providerKey);
        await _featureAppService.UpdateAsync(providerName, providerKey, input);
    }

    [HttpDelete]
    [Authorize(Roles = "admin")]
    public async Task DeleteAsync([FromQuery] string providerName, [FromQuery] string? providerKey)
    {
        EnsureHostOnly();
        _logger.LogInformation("DeleteFeatures: providerName={ProviderName} providerKey={ProviderKey}", providerName, providerKey);
        await _featureAppService.DeleteAsync(providerName, providerKey);
    }

    /// <summary>
    /// Gói cước nằm trong FeatureValues (W-15), nên tenant không được ghi/xoá feature để tự nâng gói. Chỉ host được ghi.
    /// Đọc (GET) vẫn mở cho tenant.
    /// </summary>
    private void EnsureHostOnly()
    {
        if (CurrentTenant.Id != null)
            throw new Volo.Abp.Authorization.AbpAuthorizationException("Chỉ quản trị host mới được thay đổi tính năng/gói cước.");
    }
}
