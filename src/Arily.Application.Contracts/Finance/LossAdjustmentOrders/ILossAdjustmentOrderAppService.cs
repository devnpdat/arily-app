using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Arily.Finance.LossAdjustmentOrders;

public interface ILossAdjustmentOrderAppService : IApplicationService
{
    Task<LossAdjustmentOrderDto> GetAsync(Guid id);
    Task<PagedResultDto<LossAdjustmentOrderDto>> GetListAsync(GetLossAdjustmentOrderListInput input);
    Task<LossAdjustmentOrderDto> CreateAsync(CreateLossAdjustmentOrderDto input);
    Task DeleteAsync(Guid id);

    /// <summary>Danh mục mã lý do hao hụt kèm tên hiển thị theo ngôn ngữ hiện tại.</summary>
    Task<List<LossReasonDto>> GetReasonCodesAsync();
}
