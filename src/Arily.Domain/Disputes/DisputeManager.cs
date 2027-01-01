using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Enums;
using Arily.Finance;
using Arily.Settings;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Settings;
using Volo.Abp.Uow;

namespace Arily.Disputes;

/// <summary>
/// Nghiệp vụ khiếu nại dùng chung cho endpoint thương lái (tạo thay mặt nông dân) và endpoint nông dân (P1-02 sau này).
/// Thứ tự khoá: khoá nông dân (FarmerDebtLedgerManager) trước khi đọc/ghi; khoá sinh mã KN theo tenant+năm chỉ khi tạo mới.
/// Không ghi FarmerNote/ResolutionNote ra log.
/// </summary>
public class DisputeManager : DomainService
{
    private static readonly TimeSpan NumberLockTimeout = TimeSpan.FromSeconds(10);

    private readonly IRepository<Dispute, Guid> _disputeRepository;
    private readonly IRepository<DisputeEvent, Guid> _eventRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<WeighingDeductionLine, Guid> _lineRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly ISettingProvider _settingProvider;
    private readonly IDataFilter _dataFilter;

    public DisputeManager(
        IRepository<Dispute, Guid> disputeRepository,
        IRepository<DisputeEvent, Guid> eventRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IRepository<WeighingDeductionLine, Guid> lineRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        IRepository<FarmerDebtLedger, Guid> ledgerRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        IAbpDistributedLock distributedLock,
        ISettingProvider settingProvider,
        IDataFilter dataFilter)
    {
        _disputeRepository = disputeRepository;
        _eventRepository = eventRepository;
        _ticketRepository = ticketRepository;
        _lineRepository = lineRepository;
        _orderRepository = orderRepository;
        _ledgerRepository = ledgerRepository;
        _debtLedgerManager = debtLedgerManager;
        _distributedLock = distributedLock;
        _settingProvider = settingProvider;
        _dataFilter = dataFilter;
    }

    /// <summary>Số giờ SLA của tenant hiện tại (mặc định 48).</summary>
    public async Task<int> GetSlaHoursAsync()
    {
        var value = await _settingProvider.GetOrNullAsync(ArilySettings.DisputeSlaHours);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours) && hours > 0
            ? hours
            : ArilySettings.DefaultDisputeSlaHours;
    }

    /// <summary>
    /// Tạo khiếu nại. Idempotent theo ClientRequestId; đã có khiếu nại Open/InReview/Reopened cùng (SubjectType, SubjectId, FarmerId)
    /// thì trả bản hiện có (AC-05). SubjectId không thuộc nông dân → EntityNotFoundException (404).
    /// </summary>
    public async Task<Dispute> CreateAsync(
        Guid farmerId,
        DisputeSubjectType subjectType,
        Guid subjectId,
        DisputeReasonQuick quickReason,
        string? farmerNote,
        Guid clientRequestId,
        Guid? sourceLinkId,
        DisputeActorType actorType,
        Guid? actorUserId)
    {
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);

        var byRequest = await FindByClientRequestIdAsync(farmerId, clientRequestId);
        if (byRequest != null)
            return byRequest;

        // Cùng requestId nhưng của nông dân khác: không trả về khiếu nại người khác, và báo xung đột
        // thay vì để unique index UX_Disputes_ClientRequestId nổ 500 lúc insert.
        var requestQuery = await _disputeRepository.GetQueryableAsync();
        if (await AsyncExecuter.AnyAsync(requestQuery.Where(x => x.ClientRequestId == clientRequestId)))
            throw new BusinessException(ArilyDomainErrorCodes.DisputeClientRequestConflict);

        var purchaseOrderId = await ResolveSubjectAsync(farmerId, subjectType, subjectId);

        var existing = await FindActiveAsync(farmerId, subjectType, subjectId);
        if (existing != null)
            return existing;

        var now = Clock.Now;
        var slaHours = await GetSlaHoursAsync();
        var disputeNo = await NextDisputeNoAsync(now.Year);

        var dispute = Dispute.Create(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            disputeNo,
            farmerId,
            subjectType,
            subjectId,
            purchaseOrderId,
            quickReason,
            farmerNote,
            now,
            slaHours,
            clientRequestId,
            sourceLinkId,
            actorType,
            actorUserId,
            GuidGenerator.Create(),
            out var createdEvent);

        await _disputeRepository.InsertAsync(dispute, autoSave: true);
        await _eventRepository.InsertAsync(createdEvent, autoSave: true);
        return dispute;
    }

    public async Task<Dispute> AssignAsync(Guid disputeId, Guid userId)
    {
        var dispute = await LockAndGetAsync(disputeId);
        var ev = dispute.Assign(userId, Clock.Now, GuidGenerator.Create());
        await _disputeRepository.UpdateAsync(dispute, autoSave: true);
        await _eventRepository.InsertAsync(ev, autoSave: true);
        return dispute;
    }

    public async Task<Dispute> AddNoteAsync(Guid disputeId, string? note, Guid? actorUserId)
    {
        var dispute = await LockAndGetAsync(disputeId);
        var ev = dispute.AddNote(note, actorUserId, GuidGenerator.Create());
        await _eventRepository.InsertAsync(ev, autoSave: true);
        return dispute;
    }

    /// <summary>
    /// Đóng khiếu nại. Accepted/PartiallyAccepted có AdjustmentAmount &gt; 0 thì ghi sổ nợ <see cref="FarmerDebtLedgerType.DisputeAdjustment"/>
    /// (+số tiền, làm tròn VND) trong cùng UoW. Rejected hoặc số tiền null/0: không ghi sổ.
    /// Gọi lại cùng ClientRequestId khi đã Resolved thì trả kết quả cũ, không ghi sổ lần 2.
    /// </summary>
    public async Task<Dispute> ResolveAsync(
        Guid disputeId,
        DisputeOutcome outcome,
        string? resolutionNote,
        decimal? adjustmentAmount,
        Guid? clientRequestId,
        Guid? actorUserId)
    {
        var dispute = await LockAndGetAsync(disputeId);

        if (dispute.Status == DisputeStatus.Resolved
            && clientRequestId.HasValue
            && dispute.ResolveClientRequestId == clientRequestId)
            return dispute;

        if (adjustmentAmount is < 0)
            throw new BusinessException(ArilyDomainErrorCodes.DisputeAdjustmentAmountInvalid);

        var now = Clock.Now;
        var ev = dispute.Resolve(outcome, resolutionNote, actorUserId, now, clientRequestId, GuidGenerator.Create());

        // Resolve lại sau Reopen: số tiền mới là TỔNG cuối cùng → đảo dòng điều chỉnh cũ (theo đúng ReferenceNo của nó) rồi ghi lại.
        if (dispute.AdjustmentLedgerId.HasValue)
        {
            var oldLedgerId = dispute.AdjustmentLedgerId.Value;
            var ledgerQuery = await _ledgerRepository.GetQueryableAsync();
            var oldRef = await AsyncExecuter.FirstOrDefaultAsync(
                ledgerQuery.Where(x => x.Id == oldLedgerId).Select(x => x.ReferenceNo));
            if (oldRef != null)
            {
                await _debtLedgerManager.ReverseAsync(
                    dispute.FarmerId,
                    FarmerDebtLedgerType.DisputeAdjustment,
                    oldRef,
                    $"Đảo điều chỉnh khiếu nại {dispute.DisputeNo} do xử lý lại");
            }
            dispute.ClearAdjustmentLedger();
        }

        var amount = adjustmentAmount.HasValue ? VndMoney.Round(adjustmentAmount.Value) : 0m;
        if (outcome is DisputeOutcome.Accepted or DisputeOutcome.PartiallyAccepted && amount > 0)
        {
            var referenceNo = dispute.ReopenCount == 0
                ? $"DSP-{dispute.Id:N}"
                : $"DSP-{dispute.Id:N}-{dispute.ReopenCount}";
            var ledger = await _debtLedgerManager.PostAsync(
                dispute.FarmerId,
                FarmerDebtLedgerType.DisputeAdjustment,
                amount,
                dispute.PurchaseOrderId,
                referenceNo,
                now,
                $"Điều chỉnh khiếu nại {dispute.DisputeNo}");
            dispute.SetAdjustmentLedger(ledger.Id);
        }

        await _disputeRepository.UpdateAsync(dispute, autoSave: true);
        await _eventRepository.InsertAsync(ev, autoSave: true);
        return dispute;
    }

    public async Task<Dispute> ReopenAsync(Guid disputeId, DisputeActorType actorType, Guid? actorUserId, string? reason)
    {
        var dispute = await LockAndGetAsync(disputeId);
        var ev = dispute.Reopen(actorType, actorUserId, reason, Clock.Now, await GetSlaHoursAsync(), GuidGenerator.Create());
        await _disputeRepository.UpdateAsync(dispute, autoSave: true);
        await _eventRepository.InsertAsync(ev, autoSave: true);
        return dispute;
    }

    public async Task<Dispute> WithdrawAsync(Guid disputeId, DisputeActorType actorType, Guid? actorUserId)
    {
        var dispute = await LockAndGetAsync(disputeId);
        var ev = dispute.Withdraw(actorType, actorUserId, GuidGenerator.Create());
        await _disputeRepository.UpdateAsync(dispute, autoSave: true);
        await _eventRepository.InsertAsync(ev, autoSave: true);
        return dispute;
    }

    /// <summary>
    /// Đánh dấu IsOverdue cho khiếu nại chưa Resolved/Withdrawn đã quá DueAt (giữ nguyên trạng thái) trong tenant hiện tại.
    /// Trả về số khiếu nại vừa được đánh dấu.
    /// </summary>
    public async Task<int> MarkOverdueAsync(DateTime now)
    {
        var query = await _disputeRepository.GetQueryableAsync();
        var overdue = await AsyncExecuter.ToListAsync(
            query.Where(x => !x.IsOverdue
                && x.DueAt < now
                && (x.Status == DisputeStatus.Open
                    || x.Status == DisputeStatus.InReview
                    || x.Status == DisputeStatus.Reopened)));

        var marked = 0;
        foreach (var dispute in overdue)
        {
            var ev = dispute.MarkOverdue(now, GuidGenerator.Create());
            if (ev == null)
                continue;
            await _disputeRepository.UpdateAsync(dispute);
            await _eventRepository.InsertAsync(ev);
            marked++;
        }

        return marked;
    }

    /// <summary>Số khiếu nại chưa Resolved/Withdrawn của các đơn mua đã cho.</summary>
    public async Task<Dictionary<Guid, int>> CountOpenByOrderAsync(IReadOnlyCollection<Guid> orderIds)
    {
        if (orderIds.Count == 0)
            return new Dictionary<Guid, int>();

        var query = await _disputeRepository.GetQueryableAsync();
        var rows = await AsyncExecuter.ToListAsync(
            query
                .Where(x => x.PurchaseOrderId != null
                    && orderIds.Contains(x.PurchaseOrderId.Value)
                    && (x.Status == DisputeStatus.Open
                        || x.Status == DisputeStatus.InReview
                        || x.Status == DisputeStatus.Reopened))
                .GroupBy(x => x.PurchaseOrderId!.Value)
                .Select(g => new { OrderId = g.Key, Count = g.Count() }));

        return rows.ToDictionary(x => x.OrderId, x => x.Count);
    }

    private async Task<Dispute> LockAndGetAsync(Guid disputeId)
    {
        var query = await _disputeRepository.GetQueryableAsync();
        var farmerId = await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.Id == disputeId).Select(x => (Guid?)x.FarmerId));
        if (farmerId == null)
            throw new EntityNotFoundException(typeof(Dispute), disputeId);

        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId.Value);
        return await _disputeRepository.GetAsync(disputeId);
    }

    private async Task<Dispute?> FindByClientRequestIdAsync(Guid farmerId, Guid clientRequestId)
    {
        var query = await _disputeRepository.GetQueryableAsync();
        return await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.FarmerId == farmerId && x.ClientRequestId == clientRequestId));
    }

    private async Task<Dispute?> FindActiveAsync(Guid farmerId, DisputeSubjectType subjectType, Guid subjectId)
    {
        var query = await _disputeRepository.GetQueryableAsync();
        return await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.FarmerId == farmerId
                && x.SubjectType == subjectType
                && x.SubjectId == subjectId
                && (x.Status == DisputeStatus.Open
                    || x.Status == DisputeStatus.InReview
                    || x.Status == DisputeStatus.Reopened)));
    }

    /// <summary>Kiểm tra đối tượng khiếu nại thuộc nông dân; trả về PurchaseOrderId liên quan (nếu có). Không thuộc → 404.</summary>
    private async Task<Guid?> ResolveSubjectAsync(Guid farmerId, DisputeSubjectType subjectType, Guid subjectId)
    {
        switch (subjectType)
        {
            case DisputeSubjectType.PurchaseOrder:
                return await OrderOfFarmerAsync(farmerId, subjectId, typeof(PurchaseOrder));

            case DisputeSubjectType.WeighingTicket:
            {
                var tickets = await _ticketRepository.GetQueryableAsync();
                var orderId = await AsyncExecuter.FirstOrDefaultAsync(
                    tickets.Where(x => x.Id == subjectId).Select(x => (Guid?)x.PurchaseOrderId));
                if (orderId == null)
                    throw new EntityNotFoundException(typeof(WeighingTicket), subjectId);
                return await OrderOfFarmerAsync(farmerId, orderId.Value, typeof(WeighingTicket), subjectId);
            }

            case DisputeSubjectType.DeductionLine:
            {
                var lines = await _lineRepository.GetQueryableAsync();
                var ticketId = await AsyncExecuter.FirstOrDefaultAsync(
                    lines.Where(x => x.Id == subjectId).Select(x => (Guid?)x.WeighingTicketId));
                if (ticketId == null)
                    throw new EntityNotFoundException(typeof(WeighingDeductionLine), subjectId);
                var tickets = await _ticketRepository.GetQueryableAsync();
                var orderId = await AsyncExecuter.FirstOrDefaultAsync(
                    tickets.Where(x => x.Id == ticketId.Value).Select(x => (Guid?)x.PurchaseOrderId));
                if (orderId == null)
                    throw new EntityNotFoundException(typeof(WeighingDeductionLine), subjectId);
                return await OrderOfFarmerAsync(farmerId, orderId.Value, typeof(WeighingDeductionLine), subjectId);
            }

            case DisputeSubjectType.DebtLedgerEntry:
            {
                var ledgers = await _ledgerRepository.GetQueryableAsync();
                var row = await AsyncExecuter.FirstOrDefaultAsync(
                    ledgers.Where(x => x.Id == subjectId && x.FarmerId == farmerId)
                        .Select(x => new { x.PurchaseOrderId }));
                if (row == null)
                    throw new EntityNotFoundException(typeof(FarmerDebtLedger), subjectId);
                return row.PurchaseOrderId;
            }

            default:
                throw new BusinessException(ArilyDomainErrorCodes.DisputeSubjectNotFound);
        }
    }

    private async Task<Guid> OrderOfFarmerAsync(Guid farmerId, Guid orderId, Type entityType, Guid? entityId = null)
    {
        var orders = await _orderRepository.GetQueryableAsync();
        var ok = await AsyncExecuter.AnyAsync(orders.Where(x => x.Id == orderId && x.FarmerId == farmerId));
        if (!ok)
            throw new EntityNotFoundException(entityType, entityId ?? orderId);
        return orderId;
    }

    /// <summary>
    /// Sinh mã KN-{năm}-{6 số} = số lớn nhất trong năm + 1. Khoá theo tenant+năm (giữ tới hết UoW) để hai khiếu nại
    /// của hai nông dân khác nhau không lấy cùng số; unique index (TenantId, DisputeNo) là lớp chốt cuối.
    /// </summary>
    private async Task<string> NextDisputeNoAsync(int year)
    {
        var key = $"DisputeNo:{CurrentTenant.Id}:{year}";
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;

        if (uow == null || !uow.Items.ContainsKey(key))
        {
            var handle = await _distributedLock.TryAcquireAsync(key, NumberLockTimeout);
            if (handle == null)
                throw new BusinessException(ArilyDomainErrorCodes.DisputeNumberGenerationFailed);

            if (uow == null)
            {
                await handle.DisposeAsync();
            }
            else
            {
                uow.Items[key] = handle;
                uow.Disposed += (_, _) => handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }

        var prefix = $"KN-{year}-";
        List<string> numbers;
        // Tính cả bản ghi đã xoá mềm vì unique index không loại chúng.
        using (_dataFilter.Disable<ISoftDelete>())
        {
            var query = await _disputeRepository.GetQueryableAsync();
            numbers = await AsyncExecuter.ToListAsync(
                query.Where(x => x.DisputeNo.StartsWith(prefix))
                    .OrderByDescending(x => x.DisputeNo)
                    .Select(x => x.DisputeNo)
                    .Take(1));
        }

        var last = 0;
        if (numbers.Count == 1
            && int.TryParse(numbers[0].AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            last = parsed;

        return prefix + (last + 1).ToString("D6", CultureInfo.InvariantCulture);
    }
}
