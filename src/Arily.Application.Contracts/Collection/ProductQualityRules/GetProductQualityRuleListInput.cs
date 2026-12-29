using System;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.ProductQualityRules;

public class GetProductQualityRuleListInput : PagedAndSortedResultRequestDto
{
    public Guid? ProductId { get; set; }
}
