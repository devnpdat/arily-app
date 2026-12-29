using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Collection.ProductQualityRules;

public interface IProductQualityRuleAppService : IApplicationService
{
    Task<ProductQualityRuleDto> GetAsync(Guid id);
    Task<PagedResultDto<ProductQualityRuleDto>> GetListAsync(GetProductQualityRuleListInput input);
    Task<ProductQualityRuleDto> CreateAsync(CreateProductQualityRuleDto input);
    Task<ProductQualityRuleDto> UpdateAsync(Guid id, UpdateProductQualityRuleDto input);
    Task DeleteAsync(Guid id);
}
