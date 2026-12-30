using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Finance.LossAdjustmentOrders;
using Arily.Inventory;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

[RemoteService(IsEnabled = false)]
public class LossAdjustmentOrderAppService : ArilyAppService, ILossAdjustmentOrderAppService
{
    private readonly IRepository<LossAdjustmentOrder, Guid> _repository;

    private readonly FarmerDebtLedgerManager _debtLedgerManager;

    public LossAdjustmentOrderAppService(
        IRepository<LossAdjustmentOrder, Guid> repository,
        FarmerDebtLedgerManager debtLedgerManager)
    {
        _debtLedgerManager = debtLedgerManager;
        _repository = repository;
    }

    public async Task<LossAdjustmentOrderDto> GetAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);
        return ObjectMapper.Map<LossAdjustmentOrder, LossAdjustmentOrderDto>(entity);
    }

    public async Task<PagedResultDto<LossAdjustmentOrderDto>> GetListAsync(GetLossAdjustmentOrderListInput input)
    {
        var query = await _repository.GetQueryableAsync();

        query = query
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.PurchaseOrderId.HasValue, x => x.PurchaseOrderId == input.PurchaseOrderId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value);

        var totalCount = query.Count();

        var items = query
            .OrderByDescending(x => x.CreationTime)
            .Skip(input.SkipCount)
            .Take(input.MaxResultCount)
            .ToList();

        return new PagedResultDto<LossAdjustmentOrderDto>(
            totalCount,
            ObjectMapper.Map<List<LossAdjustmentOrder>, List<LossAdjustmentOrderDto>>(items)
        );
    }

    public Task<List<LossReasonDto>> GetReasonCodesAsync()
    {
        var items = LossReasonCodes.All
            .Select(c => new LossReasonDto { Code = c, DisplayName = L[LossReasonCodes.LocalizationKey(c)] })
            .ToList();
        return Task.FromResult(items);
    }

    public async Task<LossAdjustmentOrderDto> CreateAsync(CreateLossAdjustmentOrderDto input)
    {
        // ReasonCode là tuỳ chọn: bỏ trống thì cho qua, có giá trị thì phải nằm trong danh mục.
        if (!string.IsNullOrWhiteSpace(input.ReasonCode) && !LossReasonCodes.IsValid(input.ReasonCode))
            throw new BusinessException(ArilyDomainErrorCodes.LossAdjustmentReasonCodeInvalid)
                .WithData("ReasonCode", input.ReasonCode);

        var adjustmentNo = input.AdjustmentNo;
        if (string.IsNullOrWhiteSpace(adjustmentNo))
        {
            adjustmentNo = await LazyServiceProvider.LazyGetRequiredService<Arily.Documents.DocumentNumberGenerator>()
                .NextAsync("HH", AdjustmentNoExistsAsync);
        }

        var entity = new LossAdjustmentOrder(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.LotId,
            input.FarmerId,
            input.PurchaseOrderId,
            adjustmentNo,
            input.LossQuantityKg,
            input.LossAmount
        );

        entity.ReasonCode = input.ReasonCode;
        entity.Note = input.Note;

        await _repository.InsertAsync(entity);

        // Luồng hiện chỉ có Create (không có bước duyệt) nên ghi sổ ngay khi tạo.
        await _debtLedgerManager.PostAsync(
            entity.FarmerId,
            FarmerDebtLedgerType.LossAdjustment,
            entity.LossAmount,
            entity.PurchaseOrderId,
            $"LA-{entity.Id:N}",
            Clock.Now,
            $"Lệnh hao hụt {entity.AdjustmentNo}: trừ {entity.LossQuantityKg} kg");

        return ObjectMapper.Map<LossAdjustmentOrder, LossAdjustmentOrderDto>(entity);
    }

    private async Task<bool> AdjustmentNoExistsAsync(string adjustmentNo)
    {
        using (DataFilter.Disable<ISoftDelete>())
        {
            var query = await _repository.GetQueryableAsync();
            return await AsyncExecuter.AnyAsync(query.Where(x => x.AdjustmentNo == adjustmentNo));
        }
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);

        await _repository.DeleteAsync(entity);

        await _debtLedgerManager.ReverseAsync(
            entity.FarmerId,
            FarmerDebtLedgerType.LossAdjustment,
            $"LA-{entity.Id:N}",
            $"Xoá lệnh hao hụt {entity.AdjustmentNo}");
    }
}
