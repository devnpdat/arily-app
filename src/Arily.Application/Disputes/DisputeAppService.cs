using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Notifications;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;

namespace Arily.Disputes;

/// <summary>Khiếu nại phía thương lái. Quyền kiểm tra ở Controller. Không ghi nội dung ghi chú ra log.</summary>
[RemoteService(IsEnabled = false)]
public class DisputeAppService : ArilyAppService, IDisputeAppService
{
    private readonly IRepository<Dispute, Guid> _disputeRepository;
    private readonly IRepository<DisputeEvent, Guid> _eventRepository;
    private readonly DisputeManager _disputeManager;
    private readonly NotificationOutboxEnqueuer _enqueuer;

    public DisputeAppService(
        IRepository<Dispute, Guid> disputeRepository,
        IRepository<DisputeEvent, Guid> eventRepository,
        DisputeManager disputeManager,
        NotificationOutboxEnqueuer enqueuer)
    {
        _disputeRepository = disputeRepository;
        _eventRepository = eventRepository;
        _disputeManager = disputeManager;
        _enqueuer = enqueuer;
    }

    public async Task<DisputeDto> GetAsync(Guid id)
    {
        var dispute = await _disputeRepository.GetAsync(id);
        return await MapWithEventsAsync(dispute);
    }

    public async Task<PagedResultDto<DisputeDto>> GetListAsync(GetDisputeListInput input)
    {
        var query = (await _disputeRepository.GetQueryableAsync())
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value)
            .WhereIf(input.IsOverdue.HasValue, x => x.IsOverdue == input.IsOverdue!.Value)
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.AssignedUserId.HasValue, x => x.AssignedUserId == input.AssignedUserId!.Value);

        var total = await AsyncExecuter.CountAsync(query);

        var ordered = string.IsNullOrWhiteSpace(input.Sorting)
            ? query.OrderBy(x => x.DueAt)
            : query.OrderBy(input.Sorting);

        var items = await AsyncExecuter.ToListAsync(
            ordered.Skip(input.SkipCount).Take(input.MaxResultCount));

        return new PagedResultDto<DisputeDto>(
            total,
            ObjectMapper.Map<List<Dispute>, List<DisputeDto>>(items));
    }

    public async Task<DisputeDto> AssignAsync(Guid id)
    {
        if (CurrentUser.Id == null)
            throw new AbpAuthorizationException();

        var dispute = await _disputeManager.AssignAsync(id, CurrentUser.Id.Value);
        return ObjectMapper.Map<Dispute, DisputeDto>(dispute);
    }

    public async Task<DisputeDto> ResolveAsync(Guid id, ResolveDisputeDto input)
    {
        var dispute = await _disputeManager.ResolveAsync(
            id,
            input.Outcome,
            input.ResolutionNote,
            input.AdjustmentAmount,
            input.ClientRequestId,
            CurrentUser.Id);

        await TryEnqueueResultAsync(dispute, input);
        return ObjectMapper.Map<Dispute, DisputeDto>(dispute);
    }

    /// <summary>
    /// Xếp tin kết quả cho nông dân trong cùng UoW. Lỗi xếp tin không được làm hỏng việc xử lý khiếu nại: bắt, log (không SĐT/lý do), không ném lại.
    /// Gọi lại cùng ClientRequestId thì khoá idempotency chặn tin thứ hai.
    /// </summary>
    private async Task TryEnqueueResultAsync(Dispute dispute, ResolveDisputeDto input)
    {
        try
        {
            decimal? amount = input.Outcome is DisputeOutcome.Accepted or DisputeOutcome.PartiallyAccepted
                ? input.AdjustmentAmount
                : null;
            await _enqueuer.EnqueueDisputeResultAsync(dispute, amount);
        }
        catch (Exception ex)
        {
            Logger.LogWarning("DisputeResult enqueue failed: disputeId={DisputeId} error={Type}", dispute.Id, ex.GetType().Name);
        }
    }

    public async Task<DisputeDto> CreateOnBehalfAsync(CreateDisputeOnBehalfDto input)
    {
        var dispute = await _disputeManager.CreateAsync(
            input.FarmerId,
            input.SubjectType,
            input.SubjectId,
            input.QuickReason,
            input.FarmerNote,
            input.ClientRequestId,
            null,
            DisputeActorType.User,
            CurrentUser.Id);
        return ObjectMapper.Map<Dispute, DisputeDto>(dispute);
    }

    private async Task<DisputeDto> MapWithEventsAsync(Dispute dispute)
    {
        var dto = ObjectMapper.Map<Dispute, DisputeDto>(dispute);
        var query = await _eventRepository.GetQueryableAsync();
        var events = await AsyncExecuter.ToListAsync(
            query.Where(x => x.DisputeId == dispute.Id).OrderBy(x => x.CreationTime));
        dto.Events = ObjectMapper.Map<List<DisputeEvent>, List<DisputeEventDto>>(events);
        return dto;
    }
}
