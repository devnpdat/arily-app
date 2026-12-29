using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Disputes;

public class DeductionReasonDto : EntityDto<Guid>
{
    public string Code { get; set; } = null!;
    public DeductionType Type { get; set; }
    public string Name { get; set; } = null!;
    public string? ExplainTemplate { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
}

public class WeighingDeductionLineDto : EntityDto<Guid>
{
    public Guid WeighingTicketId { get; set; }
    public DeductionType Type { get; set; }
    public Guid ReasonId { get; set; }
    public string ReasonCode { get; set; } = null!;
    public decimal QuantityKg { get; set; }
    public decimal? Percent { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public DeductionLineSource Source { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

public class CreateWeighingDeductionLineDto
{
    [Required]
    public Guid WeighingTicketId { get; set; }

    /// <summary>Bắt buộc, phải là lý do đang hoạt động. "Khác" cần ghi chú ≥ 5 ký tự.</summary>
    [Required]
    public Guid ReasonId { get; set; }

    public decimal QuantityKg { get; set; }
    public decimal? Percent { get; set; }
    public decimal Amount { get; set; }

    [StringLength(200)]
    public string? Note { get; set; }
}

public interface IWeighingDeductionLineAppService : IApplicationService
{
    Task<ListResultDto<DeductionReasonDto>> GetReasonsAsync();
    Task<ListResultDto<WeighingDeductionLineDto>> GetListAsync(Guid weighingTicketId);
    Task<WeighingDeductionLineDto> CreateAsync(CreateWeighingDeductionLineDto input);
    Task DeleteAsync(Guid id);
}
