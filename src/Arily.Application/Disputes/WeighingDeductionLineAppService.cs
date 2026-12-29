using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Enums;
using Arily.Finance;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Arily.Disputes;

/// <summary>Thương lái thêm/xoá dòng trừ cho phiếu cân. Chỉ ghi dòng trừ, không đổi sổ nợ.</summary>
[RemoteService(IsEnabled = false)]
public class WeighingDeductionLineAppService : ArilyAppService, IWeighingDeductionLineAppService
{
    private readonly IRepository<WeighingDeductionLine, Guid> _lineRepository;
    private readonly IRepository<DeductionReason, Guid> _reasonRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;

    public WeighingDeductionLineAppService(
        IRepository<WeighingDeductionLine, Guid> lineRepository,
        IRepository<DeductionReason, Guid> reasonRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        FarmerDebtLedgerManager debtLedgerManager)
    {
        _lineRepository = lineRepository;
        _reasonRepository = reasonRepository;
        _ticketRepository = ticketRepository;
        _orderRepository = orderRepository;
        _debtLedgerManager = debtLedgerManager;
    }

    public async Task<ListResultDto<DeductionReasonDto>> GetReasonsAsync()
    {
        var query = await _reasonRepository.GetQueryableAsync();
        var items = await AsyncExecuter.ToListAsync(
            query.Where(x => x.IsActive).OrderBy(x => x.SortOrder).ThenBy(x => x.Code));
        return new ListResultDto<DeductionReasonDto>(
            ObjectMapper.Map<List<DeductionReason>, List<DeductionReasonDto>>(items));
    }

    public async Task<ListResultDto<WeighingDeductionLineDto>> GetListAsync(Guid weighingTicketId)
    {
        var query = await _lineRepository.GetQueryableAsync();
        var items = await AsyncExecuter.ToListAsync(
            query.Where(x => x.WeighingTicketId == weighingTicketId).OrderBy(x => x.CreationTime));
        return new ListResultDto<WeighingDeductionLineDto>(
            ObjectMapper.Map<List<WeighingDeductionLine>, List<WeighingDeductionLineDto>>(items));
    }

    public async Task<WeighingDeductionLineDto> CreateAsync(CreateWeighingDeductionLineDto input)
    {
        var orderId = await FindOrderIdOfTicketAsync(input.WeighingTicketId);
        await LockFarmerOfOrderAsync(orderId);

        var order = await _orderRepository.GetAsync(orderId);
        PurchaseOrderGuard.EnsureOpenForDocuments(order);

        if (input.ReasonId == Guid.Empty)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionReasonRequired);
        var reason = await _reasonRepository.FindAsync(input.ReasonId);
        if (reason == null || !reason.IsActive)
            throw new BusinessException(ArilyDomainErrorCodes.DeductionReasonInvalid);

        var line = new WeighingDeductionLine(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.WeighingTicketId,
            reason,
            input.QuantityKg,
            input.Percent,
            input.Amount,
            input.Note,
            DeductionLineSource.Manual,
            CurrentUser.Id);

        await _lineRepository.InsertAsync(line, autoSave: true);
        return ObjectMapper.Map<WeighingDeductionLine, WeighingDeductionLineDto>(line);
    }

    public async Task DeleteAsync(Guid id)
    {
        var lines = await _lineRepository.GetQueryableAsync();
        var ticketId = await AsyncExecuter.FirstOrDefaultAsync(
            lines.Where(x => x.Id == id).Select(x => (Guid?)x.WeighingTicketId));
        if (ticketId == null)
            throw new EntityNotFoundException(typeof(WeighingDeductionLine), id);

        var orderId = await FindOrderIdOfTicketAsync(ticketId.Value);
        await LockFarmerOfOrderAsync(orderId);

        var order = await _orderRepository.GetAsync(orderId);
        PurchaseOrderGuard.EnsureNotLocked(order);

        var line = await _lineRepository.GetAsync(id);
        await _lineRepository.DeleteAsync(line);
    }

    private async Task<Guid> FindOrderIdOfTicketAsync(Guid ticketId)
    {
        var tickets = await _ticketRepository.GetQueryableAsync();
        var orderId = await AsyncExecuter.FirstOrDefaultAsync(
            tickets.Where(x => x.Id == ticketId).Select(x => (Guid?)x.PurchaseOrderId));
        if (orderId == null)
            throw new EntityNotFoundException(typeof(WeighingTicket), ticketId);
        return orderId.Value;
    }

    private async Task LockFarmerOfOrderAsync(Guid orderId)
    {
        var farmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_orderRepository, AsyncExecuter, orderId);
        if (farmerId == null)
            throw new EntityNotFoundException(typeof(PurchaseOrder), orderId);
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId.Value);
    }
}
