using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection.ProductQualityRules;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
public class ProductQualityRuleAppService : ArilyAppService, IProductQualityRuleAppService
{
    private readonly IRepository<ProductQualityRule, Guid> _ruleRepository;

    public ProductQualityRuleAppService(IRepository<ProductQualityRule, Guid> ruleRepository)
    {
        _ruleRepository = ruleRepository;
    }

    public async Task<ProductQualityRuleDto> GetAsync(Guid id)
    {
        var rule = await _ruleRepository.GetAsync(id);
        return ObjectMapper.Map<ProductQualityRule, ProductQualityRuleDto>(rule);
    }

    public async Task<PagedResultDto<ProductQualityRuleDto>> GetListAsync(GetProductQualityRuleListInput input)
    {
        var query = (await _ruleRepository.GetQueryableAsync())
            .WhereIf(input.ProductId.HasValue, x => x.ProductId == input.ProductId!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);

        var items = await AsyncExecuter.ToListAsync(
            query
                .OrderBy(x => x.ProductId)
                .ThenBy(x => x.Id)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<ProductQualityRuleDto>(
            totalCount,
            ObjectMapper.Map<List<ProductQualityRule>, List<ProductQualityRuleDto>>(items));
    }

    public async Task<ProductQualityRuleDto> CreateAsync(CreateProductQualityRuleDto input)
    {
        var query = await _ruleRepository.GetQueryableAsync();
        var exists = await AsyncExecuter.AnyAsync(query.Where(x => x.ProductId == input.ProductId));
        if (exists)
            throw new BusinessException(ArilyDomainErrorCodes.QualityRuleAlreadyExists);

        var rule = new ProductQualityRule(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.ProductId,
            input.UsesQualityDeduction,
            input.StandardMoisturePercent,
            input.MoistureExemptThresholdPercent,
            input.WarnImpurityPercent,
            input.WarnMoisturePercent,
            input.MoistureMode);

        await _ruleRepository.InsertAsync(rule);
        return ObjectMapper.Map<ProductQualityRule, ProductQualityRuleDto>(rule);
    }

    public async Task<ProductQualityRuleDto> UpdateAsync(Guid id, UpdateProductQualityRuleDto input)
    {
        var rule = await _ruleRepository.GetAsync(id);
        rule.Update(
            input.UsesQualityDeduction,
            input.StandardMoisturePercent,
            input.MoistureExemptThresholdPercent,
            input.WarnImpurityPercent,
            input.WarnMoisturePercent,
            input.MoistureMode);

        await _ruleRepository.UpdateAsync(rule);
        return ObjectMapper.Map<ProductQualityRule, ProductQualityRuleDto>(rule);
    }

    public async Task DeleteAsync(Guid id)
    {
        var rule = await _ruleRepository.GetAsync(id);
        await _ruleRepository.DeleteAsync(rule);
    }
}
