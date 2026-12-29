using System;
using System.Threading.Tasks;
using Arily.Collection.ProductQualityRules;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Dtos;

namespace Arily.Controllers.Collection;

[ApiController]
[Route("api/app/product-quality-rules")]
[Authorize(ArilyPermissions.ProductQualityRules.Default)]
public class ProductQualityRuleController : ArilyController
{
    private readonly IProductQualityRuleAppService _ruleAppService;
    private readonly ILogger<ProductQualityRuleController> _logger;

    public ProductQualityRuleController(
        IProductQualityRuleAppService ruleAppService,
        ILogger<ProductQualityRuleController> logger)
    {
        _ruleAppService = ruleAppService;
        _logger = logger;
    }

    [HttpGet("{id:guid}")]
    [Authorize(ArilyPermissions.ProductQualityRules.Default)]
    public async Task<ProductQualityRuleDto> GetAsync(Guid id)
    {
        _logger.LogInformation("GetProductQualityRule: id={Id}", id);
        return await _ruleAppService.GetAsync(id);
    }

    [HttpGet]
    [Authorize(ArilyPermissions.ProductQualityRules.Default)]
    public async Task<PagedResultDto<ProductQualityRuleDto>> GetListAsync([FromQuery] GetProductQualityRuleListInput input)
    {
        _logger.LogInformation("GetProductQualityRuleList: productId={ProductId}", input.ProductId);
        return await _ruleAppService.GetListAsync(input);
    }

    [HttpPost]
    [Authorize(ArilyPermissions.ProductQualityRules.Manage)]
    public async Task<ProductQualityRuleDto> CreateAsync([FromBody] CreateProductQualityRuleDto input)
    {
        _logger.LogInformation("CreateProductQualityRule: productId={ProductId}", input.ProductId);
        return await _ruleAppService.CreateAsync(input);
    }

    [HttpPut("{id:guid}")]
    [Authorize(ArilyPermissions.ProductQualityRules.Manage)]
    public async Task<ProductQualityRuleDto> UpdateAsync(Guid id, [FromBody] UpdateProductQualityRuleDto input)
    {
        _logger.LogInformation("UpdateProductQualityRule: id={Id}", id);
        return await _ruleAppService.UpdateAsync(id, input);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(ArilyPermissions.ProductQualityRules.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        _logger.LogInformation("DeleteProductQualityRule: id={Id}", id);
        await _ruleAppService.DeleteAsync(id);
    }
}
