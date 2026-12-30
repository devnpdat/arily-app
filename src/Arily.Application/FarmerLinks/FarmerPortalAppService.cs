using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Consents;
using Arily.Crm;
using Arily.Disputes;
using Arily.Enums;
using Arily.Finance;
using Arily.Privacy;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Volo.Abp.Auditing;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Arily.FarmerLinks;

/// <summary>
/// Nghiệp vụ của trang ẩn danh /f/{token}. Trả model, controller chỉ render HTML.
/// Không log token, SĐT hay IP gốc.
/// </summary>
[RemoteService(IsEnabled = false)]
[DisableAuditing]
public class FarmerPortalAppService : ArilyAppService, IFarmerPortalAppService
{
    public const int PageSize = 20;

    private readonly FarmerAccessLinkManager _linkManager;
    private readonly IRepository<FarmerAccessLink, Guid> _linkRepository;
    private readonly IRepository<FarmerLinkAccessLog, Guid> _logRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IConsentChecker _consentChecker;
    private readonly IpHasher _ipHasher;
    private readonly DisputeManager _disputeManager;
    private readonly IRepository<Dispute, Guid> _disputeRepository;
    private readonly IRepository<DisputeEvent, Guid> _eventRepository;
    private readonly IRepository<TicketAcknowledgement, Guid> _ackRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<WeighingDeductionLine, Guid> _lineRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly FarmerDebtLedgerManager _ledgerManager;
    private readonly ITenantStore _tenantStore;
    private readonly IRepository<PriceCommitment, Guid> _priceCommitmentRepository;
    private readonly IRepository<HarvestForecast, Guid> _harvestForecastRepository;
    private readonly HarvestForecastManager _harvestForecastManager;
    private readonly IRepository<FarmingDiaryEntry, Guid> _diaryRepository;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _diaryAttachmentRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly FarmingDiaryManager _diaryManager;
    private readonly IFarmerMediaStore _mediaStore;
    private readonly ConsentManager _consentManager;
    private readonly CreditStatementSigner _statementSigner;
    private readonly IRepository<CreditStatementIssue, Guid> _statementRepository;

    public FarmerPortalAppService(
        FarmerAccessLinkManager linkManager,
        IRepository<FarmerAccessLink, Guid> linkRepository,
        IRepository<FarmerLinkAccessLog, Guid> logRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<FarmerDebtLedger, Guid> ledgerRepository,
        IConsentChecker consentChecker,
        IpHasher ipHasher,
        DisputeManager disputeManager,
        IRepository<Dispute, Guid> disputeRepository,
        IRepository<DisputeEvent, Guid> eventRepository,
        IRepository<TicketAcknowledgement, Guid> ackRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        IRepository<WeighingDeductionLine, Guid> lineRepository,
        IRepository<Product, Guid> productRepository,
        FarmerDebtLedgerManager ledgerManager,
        ITenantStore tenantStore,
        IRepository<PriceCommitment, Guid> priceCommitmentRepository,
        IRepository<HarvestForecast, Guid> harvestForecastRepository,
        HarvestForecastManager harvestForecastManager,
        IRepository<FarmingDiaryEntry, Guid> diaryRepository,
        IRepository<FarmingDiaryAttachment, Guid> diaryAttachmentRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        FarmingDiaryManager diaryManager,
        IFarmerMediaStore mediaStore,
        ConsentManager consentManager,
        CreditStatementSigner statementSigner,
        IRepository<CreditStatementIssue, Guid> statementRepository)
    {
        _consentManager = consentManager;
        _statementSigner = statementSigner;
        _statementRepository = statementRepository;
        _diaryRepository = diaryRepository;
        _diaryAttachmentRepository = diaryAttachmentRepository;
        _gardenRepository = gardenRepository;
        _diaryManager = diaryManager;
        _mediaStore = mediaStore;
        _harvestForecastRepository = harvestForecastRepository;
        _harvestForecastManager = harvestForecastManager;
        _priceCommitmentRepository = priceCommitmentRepository;
        _ledgerManager = ledgerManager;
        _tenantStore = tenantStore;
        _disputeManager = disputeManager;
        _disputeRepository = disputeRepository;
        _eventRepository = eventRepository;
        _ackRepository = ackRepository;
        _ticketRepository = ticketRepository;
        _orderRepository = orderRepository;
        _lineRepository = lineRepository;
        _productRepository = productRepository;
        _linkManager = linkManager;
        _linkRepository = linkRepository;
        _logRepository = logRepository;
        _farmerRepository = farmerRepository;
        _ledgerRepository = ledgerRepository;
        _consentChecker = consentChecker;
        _ipHasher = ipHasher;
    }

    public const int MaxDisputesPerDay = 5;

    /// <summary>Link đã qua kiểm tra: còn hạn, chưa thu hồi, nông dân Active, còn consent. Đang chạy trong tenant của link.</summary>
    private sealed record LinkContext(FarmerAccessLink Link, Farmer Farmer, DateTime Now);

    /// <summary>
    /// Bước xác thực link dùng chung cho mọi endpoint: tìm link → thu hồi/hết hạn → nông dân Active → consent.
    /// Hợp lệ thì chạy <paramref name="onOk"/> trong CurrentTenant.Change(link.TenantId) rồi ghi FarmerLinkAccessLog (Ok);
    /// từ chối thì ghi log lý do và trả <paramref name="onDeny"/>. Không log token.
    /// </summary>
    private async Task<T> WithValidLinkAsync<T>(
        string? token, string? ip, string? userAgent,
        Func<LinkContext, Task<T>> onOk,
        Func<FarmerLinkAccessResult, T> onDeny)
    {
        var ipHash = _ipHasher.Hash(ip);

        // Tra theo hash, không phụ thuộc tenant. Sau đó chuyển sang tenant của link cho phần còn lại.
        var link = await _linkManager.FindBySecretAsync(token);
        if (link == null)
        {
            // Token sai/không tồn tại: không ghi DB (tránh bị spam làm phình bảng log), chỉ log ứng dụng với IpHash.
            Logger.LogInformation("FarmerPortal: link not found, ipHash={IpHash}", ipHash);
            return onDeny(FarmerLinkAccessResult.NotFound);
        }

        using (CurrentTenant.Change(link.TenantId))
        {
            var now = Clock.Now;

            async Task<T> DenyAsync(FarmerLinkAccessResult result)
            {
                await LogAsync(link.TenantId, link.Id, result, ipHash, userAgent);
                return onDeny(result);
            }

            // Tenant đã ngừng hoạt động hoặc không còn: xử lý như link bị thu hồi.
            if (link.TenantId.HasValue)
            {
                var tenant = await _tenantStore.FindAsync(link.TenantId.Value);
                if (tenant == null || !tenant.IsActive)
                    return await DenyAsync(FarmerLinkAccessResult.Revoked);
            }

            if (link.IsRevoked)
                return await DenyAsync(FarmerLinkAccessResult.Revoked);
            if (link.IsExpiredAt(now))
                return await DenyAsync(FarmerLinkAccessResult.Expired);

            var farmerQuery = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == link.FarmerId);
            var farmer = await AsyncExecuter.FirstOrDefaultAsync(farmerQuery);
            // Nông dân không còn hoạt động hoặc đã bị xoá: coi như link không còn dùng được.
            if (farmer == null || farmer.Status != FarmerStatus.Active)
                return await DenyAsync(FarmerLinkAccessResult.Revoked);

            // Mỗi lần mở đều kiểm lại consent (đã rút thì không xem được dù link còn hạn).
            if (!await _consentChecker.HasConsentAsync(link.FarmerId, ConsentPurpose.DebtView, ConsentChannel.WebLink))
                return await DenyAsync(FarmerLinkAccessResult.NoConsent);

            var value = await onOk(new LinkContext(link, farmer, now));

            await LogAsync(link.TenantId, link.Id, FarmerLinkAccessResult.Ok, ipHash, userAgent);
            return value;
        }
    }

    public Task<FarmerPortalResult> ViewAsync(string? token, string? cursor, string? ip, string? userAgent, string? productQuery = null)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                var q = productQuery?.Trim();
                if (q is { Length: > MaxProductQueryLength })
                    q = q[..MaxProductQueryLength];
                var model = await BuildModelAsync(ctx.Farmer, cursor, ctx.Now, q);
                await TryRecordAccessAsync(ctx.Link.Id, ctx.Now);
                return new FarmerPortalResult { Status = FarmerLinkAccessResult.Ok, Model = model };
            },
            status => new FarmerPortalResult { Status = status });

    public Task<FarmerTicketResult> GetTicketAsync(string? token, Guid ticketId, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                var found = await FindTicketOfFarmerAsync(ctx.Farmer.Id, ticketId);
                if (found == null)
                    return new FarmerTicketResult { Status = FarmerLinkAccessResult.NotFound };
                return new FarmerTicketResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    Ticket = await BuildTicketModelAsync(ctx.Farmer.Id, found.Value.Ticket, found.Value.Order)
                };
            },
            status => new FarmerTicketResult { Status = status });

    public Task<FarmerPortalActionResult> AcknowledgeTicketAsync(string? token, Guid ticketId, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                if (await FindTicketOfFarmerAsync(ctx.Farmer.Id, ticketId) == null)
                    return NotFoundAction();

                var query = (await _ackRepository.GetQueryableAsync())
                    .Where(x => x.WeighingTicketId == ticketId && x.FarmerId == ctx.Farmer.Id);
                var existed = await AsyncExecuter.AnyAsync(query);
                if (!existed)
                {
                    await _ackRepository.InsertAsync(
                        TicketAcknowledgement.Acknowledge(
                            GuidGenerator.Create(), CurrentTenant.Id, ticketId, ctx.Farmer.Id, ctx.Now, ctx.Link.Id),
                        autoSave: true);
                }
                return new FarmerPortalActionResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    Outcome = FarmerPortalOutcome.Ok,
                    AlreadyExisted = existed
                };
            },
            DeniedAction);

    public Task<FarmerPortalActionResult> CreateDisputeAsync(
        string? token, CreateFarmerDisputeInput input, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                if (input == null || input.ClientRequestId == Guid.Empty || !Enum.IsDefined(input.QuickReason))
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);

                if (await FindTicketOfFarmerAsync(ctx.Farmer.Id, input.TicketId) == null)
                    return NotFoundAction();

                // Khoá theo (tenant, nông dân) trước khi đếm để giới hạn 5/ngày không bị vượt khi gửi đồng thời.
                // Giữ tới hết UoW; DisputeManager.CreateAsync lấy lại cùng khoá (reentrant) nên không khoá đôi.
                await _ledgerManager.AcquireFarmerLockAsync(ctx.Farmer.Id);

                var disputes = await _disputeRepository.GetQueryableAsync();

                // 1) Gửi lặp cùng ClientRequestId: trả bản đã tạo (không tính vào giới hạn ngày).
                var byRequest = await AsyncExecuter.FirstOrDefaultAsync(
                    disputes.Where(x => x.ClientRequestId == input.ClientRequestId));
                if (byRequest != null)
                {
                    return byRequest.FarmerId == ctx.Farmer.Id
                        ? ExistingDispute(byRequest.DisputeNo)
                        : NotFoundAction();
                }

                // 2) Đã có khiếu nại đang xử lý cho phiếu này (AC-05): chuyển sang bản đó.
                var active = await AsyncExecuter.FirstOrDefaultAsync(
                    disputes.Where(x => x.FarmerId == ctx.Farmer.Id
                        && x.SubjectType == DisputeSubjectType.WeighingTicket
                        && x.SubjectId == input.TicketId
                        && (x.Status == DisputeStatus.Open
                            || x.Status == DisputeStatus.InReview
                            || x.Status == DisputeStatus.Reopened)));
                if (active != null)
                    return ExistingDispute(active.DisputeNo);

                // 3) Giới hạn 5 khiếu nại mới mỗi nông dân mỗi ngày (ngày theo giờ VN).
                var (dayStart, dayEnd) = VietnamDayRange(ctx.Now);
                var todayCount = await AsyncExecuter.CountAsync(
                    disputes.Where(x => x.FarmerId == ctx.Farmer.Id && x.OpenedAt >= dayStart && x.OpenedAt < dayEnd));
                if (todayCount >= MaxDisputesPerDay)
                    return ActionOutcome(FarmerPortalOutcome.TooManyDisputes);

                try
                {
                    var dispute = await _disputeManager.CreateAsync(
                        ctx.Farmer.Id,
                        DisputeSubjectType.WeighingTicket,
                        input.TicketId,
                        input.QuickReason,
                        SanitizeNote(input.Note),
                        input.ClientRequestId,
                        ctx.Link.Id,
                        DisputeActorType.Farmer,
                        null);
                    return new FarmerPortalActionResult
                    {
                        Status = FarmerLinkAccessResult.Ok,
                        Outcome = FarmerPortalOutcome.Ok,
                        DisputeNo = dispute.DisputeNo
                    };
                }
                catch (EntityNotFoundException)
                {
                    return NotFoundAction();
                }
            },
            DeniedAction);

    public Task<FarmerDisputeResult> GetDisputeAsync(string? token, string? disputeNo, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                var dispute = await FindDisputeOfFarmerAsync(ctx.Farmer.Id, disputeNo);
                if (dispute == null)
                    return new FarmerDisputeResult { Status = FarmerLinkAccessResult.NotFound };
                return new FarmerDisputeResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    Dispute = await BuildDisputeModelAsync(dispute)
                };
            },
            status => new FarmerDisputeResult { Status = status });

    public Task<FarmerPortalActionResult> SubmitFeedbackAsync(
        string? token, string? disputeNo, bool agree, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                var dispute = await FindDisputeOfFarmerAsync(ctx.Farmer.Id, disputeNo);
                if (dispute == null)
                    return NotFoundAction();

                // Đã phản hồi rồi: gửi lại không đổi gì.
                if (dispute.FarmerFeedback != null)
                    return ExistingDispute(dispute.DisputeNo);
                if (dispute.Status != DisputeStatus.Resolved)
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput, dispute.DisputeNo);

                var outcome = FarmerPortalOutcome.Ok;
                var reopened = false;
                if (!agree)
                {
                    try
                    {
                        // Luật mở lại (≤ 7 ngày, tối đa 1 lần) nằm trong Dispute.Reopen.
                        await _disputeManager.ReopenAsync(dispute.Id, DisputeActorType.Farmer, null, null);
                        reopened = true;
                    }
                    catch (BusinessException)
                    {
                        outcome = FarmerPortalOutcome.ReopenNotAllowed;
                    }
                }

                // Mở lại thành công = vòng xử lý mới, để trống phản hồi cho lần Resolved kế tiếp.
                // Không mở lại được thì ghi phản hồi để không hỏi lại.
                dispute.FarmerFeedback = reopened ? null : agree ? DisputeFarmerFeedback.Ack : DisputeFarmerFeedback.NotAgree;
                try
                {
                    await _disputeRepository.UpdateAsync(dispute, autoSave: true);
                }
                catch (AbpDbConcurrencyException)
                {
                    // Request khác đã ghi phản hồi cùng lúc: đọc lại, đã có phản hồi thì trả kết quả như gửi lặp.
                    var current = await FindDisputeOfFarmerAsync(ctx.Farmer.Id, disputeNo);
                    if (current == null)
                        return NotFoundAction();
                    if (current.FarmerFeedback != null)
                        return ExistingDispute(current.DisputeNo);
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput, current.DisputeNo);
                }

                return new FarmerPortalActionResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    Outcome = outcome,
                    DisputeNo = dispute.DisputeNo
                };
            },
            DeniedAction);

    public Task<FarmerPortalActionResult> ConfirmPriceCommitmentAsync(string? token, Guid id, string? ip, string? userAgent)
        => ActOnPriceCommitmentAsync(token, id, ip, userAgent,
            (c, now, today, ipHash) => c.Confirm(now, today, ipHash));

    public Task<FarmerPortalActionResult> RejectPriceCommitmentAsync(string? token, Guid id, string? reason, string? ip, string? userAgent)
    {
        // Cắt lý do về 200 ký tự trước khi vào entity (entity báo lỗi nếu dài hơn).
        var clean = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (clean != null && clean.Length > PriceCommitment.RejectReasonMaxLength)
            clean = clean[..PriceCommitment.RejectReasonMaxLength];
        return ActOnPriceCommitmentAsync(token, id, ip, userAgent,
            (c, now, today, _) => c.Reject(now, today, clean));
    }

    /// <summary>
    /// Xác nhận/từ chối giá hẹn của chính nông dân (giá hẹn của người khác → NotFound như token sai).
    /// <paramref name="act"/> trả false khi đã ở trạng thái đích (gọi lặp: không đổi gì, không lỗi).
    /// </summary>
    private Task<FarmerPortalActionResult> ActOnPriceCommitmentAsync(
        string? token, Guid id, string? ip, string? userAgent,
        Func<PriceCommitment, DateTime, DateOnly, string?, bool> act)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                // Khoá nông dân để hai request đồng thời xử lý tuần tự (cùng khoá với các thao tác khác của nông dân).
                await _ledgerManager.AcquireFarmerLockAsync(ctx.Farmer.Id);

                var found = await FindPriceCommitmentOfFarmerAsync(ctx.Farmer.Id, id);
                if (found == null)
                    return NotFoundAction();

                var today = Arily.PriceBoard.PriceBoardManager.ToVnDate(ctx.Now.ToUniversalTime());
                bool changed;
                try
                {
                    changed = act(found, ctx.Now, today, _ipHasher.Hash(ip));
                }
                catch (BusinessException)
                {
                    // Sai trạng thái (Draft/Cancelled/đã chọn ngược lại) hoặc quá hạn thu hoạch.
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);
                }

                if (!changed)
                    return new FarmerPortalActionResult
                    {
                        Status = FarmerLinkAccessResult.Ok,
                        Outcome = FarmerPortalOutcome.Ok,
                        AlreadyExisted = true
                    };

                try
                {
                    await _priceCommitmentRepository.UpdateAsync(found, autoSave: true);
                }
                catch (AbpDbConcurrencyException)
                {
                    // Request khác đã xử lý cùng lúc: đọc lại, đã ở trạng thái Confirmed/Rejected thì coi như gọi lặp.
                    var current = await FindPriceCommitmentOfFarmerAsync(ctx.Farmer.Id, id);
                    if (current == null)
                        return NotFoundAction();
                    var done = current.Status == PriceCommitmentStatus.Confirmed
                               || current.Status == PriceCommitmentStatus.Rejected;
                    return done
                        ? new FarmerPortalActionResult
                        {
                            Status = FarmerLinkAccessResult.Ok,
                            Outcome = FarmerPortalOutcome.Ok,
                            AlreadyExisted = true
                        }
                        : ActionOutcome(FarmerPortalOutcome.InvalidInput);
                }

                return new FarmerPortalActionResult { Status = FarmerLinkAccessResult.Ok, Outcome = FarmerPortalOutcome.Ok };
            },
            DeniedAction);

    public Task<FarmerPortalActionResult> CreateHarvestForecastAsync(
        string? token, CreateFarmerHarvestForecastInput input, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                if (input == null)
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);

                try
                {
                    // Manager khoá nông dân, kiểm sản phẩm Active, vườn thuộc nông dân, ngày/kg và giới hạn 20 dự báo Active.
                    await _harvestForecastManager.CreateAsync(
                        ctx.Farmer.Id, input.ProductId, input.GardenId, input.ExpectedFrom, input.ExpectedTo,
                        input.EstimatedKg, input.Note, HarvestForecastSource.Portal, _ipHasher.Hash(ip));
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.HarvestForecastGardenMismatch)
                {
                    // Vườn của người khác: cùng kết quả với token sai.
                    return NotFoundAction();
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.HarvestForecastTooManyActive)
                {
                    return ActionOutcome(FarmerPortalOutcome.TooManyForecasts);
                }
                catch (BusinessException)
                {
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);
                }

                return ActionOutcome(FarmerPortalOutcome.Ok);
            },
            DeniedAction);

    public Task<FarmerPortalActionResult> CancelHarvestForecastAsync(string? token, Guid id, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                await _ledgerManager.AcquireFarmerLockAsync(ctx.Farmer.Id);

                var query = (await _harvestForecastRepository.GetQueryableAsync())
                    .Where(x => x.Id == id && x.FarmerId == ctx.Farmer.Id);
                var found = await AsyncExecuter.FirstOrDefaultAsync(query);
                if (found == null)
                    return NotFoundAction();

                if (found.Status == HarvestForecastStatus.Cancelled)
                    return new FarmerPortalActionResult
                    {
                        Status = FarmerLinkAccessResult.Ok,
                        Outcome = FarmerPortalOutcome.Ok,
                        AlreadyExisted = true
                    };

                try
                {
                    found.Cancel();
                }
                catch (BusinessException)
                {
                    // Đã thu hoạch xong: không huỷ được.
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);
                }

                try
                {
                    await _harvestForecastRepository.UpdateAsync(found, autoSave: true);
                }
                catch (AbpDbConcurrencyException)
                {
                    var current = await AsyncExecuter.FirstOrDefaultAsync(
                        (await _harvestForecastRepository.GetQueryableAsync()).Where(x => x.Id == id && x.FarmerId == ctx.Farmer.Id));
                    return current?.Status == HarvestForecastStatus.Cancelled
                        ? new FarmerPortalActionResult
                        {
                            Status = FarmerLinkAccessResult.Ok,
                            Outcome = FarmerPortalOutcome.Ok,
                            AlreadyExisted = true
                        }
                        : ActionOutcome(FarmerPortalOutcome.InvalidInput);
                }

                return ActionOutcome(FarmerPortalOutcome.Ok);
            },
            DeniedAction);

    public const int DiaryPageSize = 20;

    public Task<FarmerDiaryResult> GetDiaryAsync(string? token, string? cursor, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                var farmerId = ctx.Farmer.Id;
                var query = (await _diaryRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId);
                if (TryParseDiaryCursor(cursor, out var cPerformed, out var cCreated, out var cId))
                {
                    var cDate = DateOnly.FromDayNumber((int)cPerformed);
                    var cTime = new DateTime(cCreated, DateTimeKind.Utc);
                    query = query.Where(x => x.PerformedOn < cDate
                        || (x.PerformedOn == cDate && x.CreationTime < cTime)
                        || (x.PerformedOn == cDate && x.CreationTime == cTime && x.Id.CompareTo(cId) < 0));
                }

                var page = await AsyncExecuter.ToListAsync(query
                    .OrderByDescending(x => x.PerformedOn).ThenByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
                    .Take(DiaryPageSize + 1));
                var hasMore = page.Count > DiaryPageSize;
                if (hasMore)
                    page.RemoveAt(page.Count - 1);

                var gardens = await AsyncExecuter.ToListAsync(
                    (await _gardenRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).OrderBy(x => x.GardenName));
                var gardenNames = gardens.ToDictionary(x => x.Id, x => x.GardenName);

                var entryIds = page.Select(x => x.Id).ToList();
                var attachments = entryIds.Count == 0
                    ? new List<FarmingDiaryAttachment>()
                    : await AsyncExecuter.ToListAsync(
                        (await _diaryAttachmentRepository.GetQueryableAsync())
                        .Where(x => x.FarmerId == farmerId && entryIds.Contains(x.EntryId))
                        .OrderBy(x => x.CreationTime));

                await TryRecordAccessAsync(ctx.Link.Id, ctx.Now);
                return new FarmerDiaryResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    GardenOptions = gardens.Select(g => new PortalGardenOption { Id = g.Id, Name = g.GardenName }).ToList(),
                    Entries = page.Select(e => new PortalDiaryEntryRow
                    {
                        Id = e.Id,
                        PerformedOn = e.PerformedOn,
                        EventType = e.EventType,
                        GardenName = e.GardenId.HasValue && gardenNames.TryGetValue(e.GardenId.Value, out var n) ? n : null,
                        Note = e.Note,
                        InputName = e.InputName,
                        Dosage = e.Dosage,
                        Attachments = attachments.Where(a => a.EntryId == e.Id)
                            .Select(a => new PortalDiaryAttachment { Id = a.Id, Kind = a.Kind }).ToList()
                    }).ToList(),
                    NextCursor = hasMore ? EncodeDiaryCursor(page[^1]) : null
                };
            },
            status => new FarmerDiaryResult { Status = status });

    public Task<FarmerPortalActionResult> CreateDiaryEntryAsync(
        string? token, CreateFarmerDiaryEntryInput input, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                if (input == null)
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);

                try
                {
                    var uploads = (input.Uploads ?? new()).Select(u => new FarmingDiaryUpload(u.Kind, u.Content)).ToList();
                    await _diaryManager.CreateAsync(
                        ctx.Farmer.Id, input.GardenId, input.EventType, input.PerformedOn, input.Note,
                        input.InputName, input.Dosage, FarmingDiarySource.FarmerPortal, _ipHasher.Hash(ip), uploads);
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.FarmingDiaryGardenMismatch)
                {
                    return NotFoundAction();
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.FarmingDiaryTooManyPerDay)
                {
                    return ActionOutcome(FarmerPortalOutcome.TooManyDiaryEntries);
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.FarmingDiaryTooManyFiles)
                {
                    return ActionOutcome(FarmerPortalOutcome.DiaryTooManyFiles);
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.FarmingDiaryFileTooLarge)
                {
                    return ActionOutcome(FarmerPortalOutcome.DiaryFileTooLarge);
                }
                catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.FarmingDiaryFileInvalid)
                {
                    return ActionOutcome(FarmerPortalOutcome.DiaryFileInvalid);
                }
                catch (BusinessException)
                {
                    return ActionOutcome(FarmerPortalOutcome.InvalidInput);
                }

                return ActionOutcome(FarmerPortalOutcome.Ok);
            },
            DeniedAction);

    public Task<FarmerDiaryFileResult> OpenDiaryAttachmentAsync(string? token, Guid attachmentId, string? ip, string? userAgent)
        => WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                // FarmerId trong điều kiện: tệp của nông dân khác cho cùng kết quả với tệp không tồn tại.
                var found = await AsyncExecuter.FirstOrDefaultAsync(
                    (await _diaryAttachmentRepository.GetQueryableAsync())
                    .Where(x => x.Id == attachmentId && x.FarmerId == ctx.Farmer.Id));
                if (found == null)
                    return new FarmerDiaryFileResult { Status = FarmerLinkAccessResult.NotFound };

                var stream = await _mediaStore.OpenAsync(found.StorageKey);
                if (stream == null)
                    return new FarmerDiaryFileResult { Status = FarmerLinkAccessResult.NotFound };

                return new FarmerDiaryFileResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    Content = stream,
                    ContentType = found.ContentType
                };
            },
            status => new FarmerDiaryFileResult { Status = status });

    /// <summary>Cursor nhật ký: Base64Url của "performedDayNumber.createdTicks.id" của dòng cuối trang.</summary>
    public static string EncodeDiaryCursor(FarmingDiaryEntry last)
    {
        var raw = $"{last.PerformedOn.DayNumber}.{DateTime.SpecifyKind(last.CreationTime, DateTimeKind.Utc).Ticks}.{last.Id:N}";
        return Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(raw))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static bool TryParseDiaryCursor(string? cursor, out long dayNumber, out long createdTicks, out Guid id)
    {
        dayNumber = createdTicks = 0;
        id = Guid.Empty;
        if (string.IsNullOrEmpty(cursor) || cursor.Length > 200)
            return false;
        try
        {
            var b64 = cursor.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            var parts = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(b64)).Split('.');
            return parts.Length == 3
                && long.TryParse(parts[0], out dayNumber) && dayNumber >= 0 && dayNumber <= DateOnly.MaxValue.DayNumber
                && long.TryParse(parts[1], out createdTicks) && createdTicks > 0 && createdTicks <= DateTime.MaxValue.Ticks
                && Guid.TryParseExact(parts[2], "N", out id);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private async Task<PriceCommitment?> FindPriceCommitmentOfFarmerAsync(Guid farmerId, Guid id)
    {
        // Đang trong tenant của link; điều kiện FarmerId loại giá hẹn của nông dân khác.
        var query = (await _priceCommitmentRepository.GetQueryableAsync())
            .Where(x => x.Id == id && x.FarmerId == farmerId);
        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }

    private static FarmerPortalActionResult DeniedAction(FarmerLinkAccessResult status)
        => new() { Status = status, Outcome = FarmerPortalOutcome.NotFound };

    /// <summary>Đối tượng không thuộc nông dân: cùng kết quả với token sai (Status = NotFound).</summary>
    private static FarmerPortalActionResult NotFoundAction()
        => new() { Status = FarmerLinkAccessResult.NotFound, Outcome = FarmerPortalOutcome.NotFound };

    private static FarmerPortalActionResult ActionOutcome(FarmerPortalOutcome outcome, string? disputeNo = null)
        => new() { Status = FarmerLinkAccessResult.Ok, Outcome = outcome, DisputeNo = disputeNo };

    private static FarmerPortalActionResult ExistingDispute(string disputeNo)
        => new()
        {
            Status = FarmerLinkAccessResult.Ok,
            Outcome = FarmerPortalOutcome.Ok,
            DisputeNo = disputeNo,
            AlreadyExisted = true
        };

    private async Task<(WeighingTicket Ticket, PurchaseOrder Order)?> FindTicketOfFarmerAsync(Guid farmerId, Guid ticketId)
    {
        // Đang trong tenant của link: phiếu khác tenant bị bộ lọc đa tenant loại, phiếu của nông dân khác bị điều kiện FarmerId loại.
        var tickets = await _ticketRepository.GetQueryableAsync();
        var orders = await _orderRepository.GetQueryableAsync();
        var query = from t in tickets
                    join o in orders on t.PurchaseOrderId equals o.Id
                    where t.Id == ticketId && o.FarmerId == farmerId
                    select new { Ticket = t, Order = o };
        var row = await AsyncExecuter.FirstOrDefaultAsync(query);
        return row == null ? null : (row.Ticket, row.Order);
    }

    private async Task<Dispute?> FindDisputeOfFarmerAsync(Guid farmerId, string? disputeNo)
    {
        if (string.IsNullOrWhiteSpace(disputeNo) || disputeNo.Length > Dispute.DisputeNoMaxLength)
            return null;
        var query = (await _disputeRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId && x.DisputeNo == disputeNo);
        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }

    private async Task<FarmerTicketModel> BuildTicketModelAsync(Guid farmerId, WeighingTicket ticket, PurchaseOrder order)
    {
        var productQuery = (await _productRepository.GetQueryableAsync()).Where(x => x.Id == order.ProductId).Select(x => x.Name);
        var productName = await AsyncExecuter.FirstOrDefaultAsync(productQuery) ?? "Sản phẩm";

        var lineQuery = (await _lineRepository.GetQueryableAsync())
            .Where(x => x.WeighingTicketId == ticket.Id)
            .OrderBy(x => x.CreationTime);
        var lines = await AsyncExecuter.ToListAsync(lineQuery);

        var deductions = new List<PortalDeductionLine>();
        if (ticket.TareWeightKg > 0)
            deductions.Add(FarmerPortalExplainer.Explain(DeductionType.Tare, ticket.TareWeightKg, null, null));
        foreach (var l in lines.Where(x => x.Type != DeductionType.Tare))
            deductions.Add(FarmerPortalExplainer.Explain(l.Type, l.QuantityKg, l.Percent, l.Note));
        // Phiếu cũ chưa có dòng trừ nhưng đã có khối lượng trừ trên phiếu.
        if (!lines.Any(x => x.Type == DeductionType.Impurity) && ticket.ImpurityKg > 0)
            deductions.Add(FarmerPortalExplainer.Explain(DeductionType.Impurity, ticket.ImpurityKg, ticket.ImpurityPercent, null));
        if (!lines.Any(x => x.Type == DeductionType.Moisture) && ticket.MoistureKg > 0)
            deductions.Add(FarmerPortalExplainer.Explain(DeductionType.Moisture, ticket.MoistureKg, ticket.MoisturePercent, null));

        var acked = await AsyncExecuter.AnyAsync(
            (await _ackRepository.GetQueryableAsync()).Where(x => x.WeighingTicketId == ticket.Id && x.FarmerId == farmerId));
        var activeNo = await AsyncExecuter.FirstOrDefaultAsync(
            (await _disputeRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId
                    && x.SubjectType == DisputeSubjectType.WeighingTicket
                    && x.SubjectId == ticket.Id
                    && (x.Status == DisputeStatus.Open
                        || x.Status == DisputeStatus.InReview
                        || x.Status == DisputeStatus.Reopened))
                .Select(x => x.DisputeNo));

        return new FarmerTicketModel
        {
            TicketId = ticket.Id,
            TicketNo = ticket.TicketNo,
            Date = ticket.WeighedAt,
            ProductName = productName,
            GrossWeightKg = ticket.GrossWeightKg,
            TareWeightKg = ticket.TareWeightKg,
            NetWeightKg = ticket.NetWeightKg,
            PayableWeightKg = ticket.PayableWeightKg,
            InputUnit = ticket.InputUnit,
            UnitPriceVnd = VndMoney.Round(order.UnitPrice),
            // Cùng công thức với bút toán sổ nợ của phiếu cân (WeighingTicketAppService).
            TotalAmountVnd = VndMoney.Round(ticket.PayableWeightKg * order.UnitPrice),
            Deductions = deductions,
            Acknowledged = acked,
            ActiveDisputeNo = activeNo,
            NewClientRequestId = GuidGenerator.Create()
        };
    }

    private async Task<FarmerDisputeModel> BuildDisputeModelAsync(Dispute dispute)
    {
        // Chỉ sự kiện công khai. Không lấy Note nội bộ, không lấy ActorUserId.
        var eventQuery = (await _eventRepository.GetQueryableAsync())
            .Where(x => x.DisputeId == dispute.Id)
            .OrderBy(x => x.CreationTime);
        var events = await AsyncExecuter.ToListAsync(eventQuery);

        var publicEvents = new List<PortalDisputeEvent>();
        foreach (var e in events)
        {
            var label = e.EventType switch
            {
                DisputeEventType.Created => "Đã nhận khiếu nại của bác",
                DisputeEventType.Assigned when e.FromStatus != e.ToStatus => "Thương lái đang xem xét",
                DisputeEventType.StatusChanged when e.ToStatus == DisputeStatus.Withdrawn => "Khiếu nại đã được rút",
                DisputeEventType.Resolved => "Đã có kết quả",
                DisputeEventType.Reopened => "Bác chưa đồng ý, khiếu nại được xem xét lại",
                _ => null
            };
            if (label != null)
                publicEvents.Add(new PortalDisputeEvent { At = e.CreationTime, Label = label });
        }

        var resolved = dispute.Status == DisputeStatus.Resolved;
        return new FarmerDisputeModel
        {
            DisputeNo = dispute.DisputeNo,
            SubjectId = dispute.SubjectId,
            Status = dispute.Status,
            StatusLabel = DisputeStatusLabel(dispute.Status),
            OpenedAt = dispute.OpenedAt,
            DueAt = dispute.DueAt,
            IsResolved = resolved,
            OutcomeLabel = resolved ? DisputeOutcomeLabel(dispute.Outcome) : null,
            Explanation = resolved ? dispute.ResolutionNote : null,
            Feedback = dispute.FarmerFeedback,
            CanGiveFeedback = resolved && dispute.FarmerFeedback == null,
            Events = publicEvents
        };
    }

    public static string DisputeStatusLabel(DisputeStatus status) => status switch
    {
        DisputeStatus.Open => "Đã nhận, đang chờ xử lý",
        DisputeStatus.InReview => "Thương lái đang xem xét",
        DisputeStatus.Resolved => "Đã có kết quả",
        DisputeStatus.Reopened => "Đang xem xét lại",
        DisputeStatus.Withdrawn => "Đã rút",
        _ => "Đang xử lý"
    };

    public static string DisputeOutcomeLabel(DisputeOutcome outcome) => outcome switch
    {
        DisputeOutcome.Accepted => "Thương lái đồng ý điều chỉnh",
        DisputeOutcome.PartiallyAccepted => "Thương lái điều chỉnh một phần",
        DisputeOutcome.Rejected => "Giữ nguyên như phiếu",
        _ => "Chưa có kết quả"
    };

    /// <summary>Làm sạch ghi chú: bỏ ký tự điều khiển (xuống dòng/tab đổi thành dấu cách), trim, tối đa 500 ký tự. Rỗng → null.</summary>
    public static string? SanitizeNote(string? note)
    {
        if (string.IsNullOrEmpty(note))
            return null;

        var sb = new System.Text.StringBuilder(Math.Min(note.Length, Dispute.FarmerNoteMaxLength + 8));
        foreach (var c in note)
        {
            if (c is '\r' or '\n' or '\t')
            {
                // Xuống dòng/tab thành 1 dấu cách, không để dư nhiều dấu cách liền nhau.
                if (sb.Length > 0 && sb[^1] != ' ')
                    sb.Append(' ');
            }
            else if (!char.IsControl(c))
                sb.Append(c);
        }

        var text = sb.ToString().Trim();
        if (text.Length > Dispute.FarmerNoteMaxLength)
        {
            var cut = Dispute.FarmerNoteMaxLength;
            // Không cắt giữa cặp surrogate.
            if (char.IsHighSurrogate(text[cut - 1]))
                cut--;
            text = text[..cut].TrimEnd();
        }
        return text.Length == 0 ? null : text;
    }

    /// <summary>Khoảng [đầu ngày, cuối ngày) theo giờ Việt Nam (UTC+7) của thời điểm now, trả về theo kind của Clock.</summary>
    private (DateTime Start, DateTime End) VietnamDayRange(DateTime now)
    {
        var utc = now.Kind == DateTimeKind.Local ? now.ToUniversalTime() : DateTime.SpecifyKind(now, DateTimeKind.Utc);
        var vnDayStart = utc.AddHours(7).Date;
        var startUtc = DateTime.SpecifyKind(vnDayStart.AddHours(-7), DateTimeKind.Utc);
        return (Clock.Normalize(startUtc), Clock.Normalize(startUtc.AddDays(1)));
    }

    /// <summary>Dòng Purchase: ưu tiên SourceWeighingTicketId; chỉ khi null (dữ liệu cũ) mới đoán từ ReferenceNo.</summary>
    public static Guid? TicketIdOf(FarmerDebtLedger row)
        => row.LedgerType != FarmerDebtLedgerType.Purchase
            ? null
            : row.SourceWeighingTicketId ?? TicketIdFromReference(row.LedgerType, row.ReferenceNo);

    /// <summary>Quy ước sổ nợ của phiếu cân: ReferenceNo = "WT-{ticketId:N}" (dòng Purchase).</summary>
    public static Guid? TicketIdFromReference(FarmerDebtLedgerType type, string? referenceNo)
    {
        if (type != FarmerDebtLedgerType.Purchase || referenceNo == null
            || referenceNo.Length != 35 || !referenceNo.StartsWith("WT-", StringComparison.Ordinal))
            return null;
        return Guid.TryParseExact(referenceNo.AsSpan(3), "N", out var id) ? id : null;
    }

    /// <summary>
    /// Đếm lượt truy cập là best-effort: chạy trong UoW riêng, đọc lại link mới nhất và bỏ qua xung đột đồng thời
    /// (2 người cùng mở link) để trang vẫn trả Ok. Không log token.
    /// </summary>
    private async Task TryRecordAccessAsync(Guid linkId, DateTime now)
    {
        try
        {
            using var uow = UnitOfWorkManager.Begin(new AbpUnitOfWorkOptions(), requiresNew: true);
            var query = (await _linkRepository.GetQueryableAsync()).Where(x => x.Id == linkId);
            var fresh = await AsyncExecuter.FirstOrDefaultAsync(query);
            if (fresh != null)
            {
                fresh.RecordAccess(now);
                await _linkRepository.UpdateAsync(fresh, autoSave: true);
            }
            await uow.CompleteAsync();
        }
        catch (AbpDbConcurrencyException)
        {
            // Bỏ qua: lượt đếm có thể thiếu 1, không ảnh hưởng người xem.
        }
    }

    private async Task LogAsync(Guid? tenantId, Guid? linkId, FarmerLinkAccessResult result, string? ipHash, string? userAgent)
    {
        var log = FarmerLinkAccessLog.Create(GuidGenerator.Create(), tenantId, linkId, result, ipHash, userAgent);
        await _logRepository.InsertAsync(log, autoSave: true);
    }

    private async Task<FarmerPortalViewModel> BuildModelAsync(Farmer farmer, string? cursor, DateTime now, string? productQuery = null)
    {
        // Số dư hiện tại = RunningBalance của dòng ghi sổ mới nhất (như FarmerDebtLedgerManager).
        var latestQuery = (await _ledgerRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmer.Id)
            .OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id);
        var latest = await AsyncExecuter.FirstOrDefaultAsync(latestQuery);

        // Keyset: các dòng đứng sau dòng cuối của trang trước, theo (TransactionDate, CreationTime, Id) giảm dần.
        var rowsQueryable = (await _ledgerRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmer.Id);
        if (TryParseCursor(cursor, out var cTx, out var cCreated, out var cId))
        {
            var txDate = Clock.Normalize(new DateTime(cTx));
            var created = Clock.Normalize(new DateTime(cCreated));
            rowsQueryable = rowsQueryable.Where(x =>
                x.TransactionDate < txDate
                || (x.TransactionDate == txDate && x.CreationTime < created)
                || (x.TransactionDate == txDate && x.CreationTime == created && x.Id.CompareTo(cId) < 0));
        }
        var rowsQuery = rowsQueryable
            .OrderByDescending(x => x.TransactionDate).ThenByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
            .Take(PageSize + 1);
        var rows = await AsyncExecuter.ToListAsync(rowsQuery);

        var hasMore = rows.Count > PageSize;
        var page = rows.Take(PageSize).ToList();
        var balance = VndMoney.Round(latest?.RunningBalance ?? 0m);
        var commitments = await BuildPriceCommitmentRowsAsync(farmer.Id, now);
        var (forecasts, productOptions, filterVisible) = await BuildHarvestForecastPartsAsync(farmer.Id, now, productQuery);
        return new FarmerPortalViewModel
        {
            ProductFilterVisible = filterVisible,
            ProductQuery = string.IsNullOrWhiteSpace(productQuery) ? null : productQuery.Trim(),
            PriceCommitments = commitments,
            HarvestForecasts = forecasts,
            ProductOptions = productOptions,
            DisplayName = FormatName(farmer.FullName),
            MaskedPhone = PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            BalanceVnd = balance,
            BalanceDirection = FarmerPortalViewModel.DirectionOf(balance),
            AsOf = now,
            Rows = page.Select(x => new PortalLedgerRow
            {
                Date = x.TransactionDate,
                Kind = x.LedgerType,
                KindLabel = KindLabel(x.LedgerType),
                Ref = x.ReferenceNo,
                TicketId = TicketIdOf(x),
                AmountVnd = VndMoney.Round(x.Amount),
                BalanceAfterVnd = VndMoney.Round(x.RunningBalance)
            }).ToList(),
            NextCursor = hasMore ? EncodeCursor(page[^1]) : null
        };
    }

    /// <summary>P3-06: dự báo Active của nông dân (tối đa 20) và danh sách sản phẩm Active cho form.</summary>
    private async Task<(List<PortalHarvestForecastRow>, List<PortalProductOption>, bool)> BuildHarvestForecastPartsAsync(
        Guid farmerId, DateTime now, string? productQuery)
    {
        var query = (await _harvestForecastRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId && x.Status == HarvestForecastStatus.Active)
            .OrderBy(x => x.ExpectedFrom).ThenBy(x => x.Id)
            .Take(HarvestForecast.MaxActivePerFarmer);
        var items = await AsyncExecuter.ToListAsync(query);

        // P3-06b: sản phẩm nông dân đã bán trong 365 ngày (đơn đã xác nhận/hoàn tất) lên đầu, rồi các sản phẩm
        // đang hoạt động còn lại theo tên; tối đa MaxProductOptions. Có q thì lọc theo tên (không phân biệt hoa thường, dấu).
        var soldSince = now.AddDays(-SoldProductLookbackDays);
        var soldQuery = (await _orderRepository.GetQueryableAsync())
            .Where(o => o.FarmerId == farmerId && o.PurchaseDate >= soldSince
                        && (o.Status == PurchaseOrderStatus.Confirmed || o.Status == PurchaseOrderStatus.Completed))
            .Select(o => o.ProductId)
            .Distinct();
        var soldIds = (await AsyncExecuter.ToListAsync(soldQuery)).ToHashSet();

        var activeQuery = (await _productRepository.GetQueryableAsync())
            .Where(x => x.Status == CommonStatus.Active)
            .Select(x => new { x.Id, x.Name });
        var active = await AsyncExecuter.ToListAsync(activeQuery);

        var needle = FoldForSearch(productQuery);
        var matched = needle.Length == 0
            ? active
            : active.Where(x => FoldForSearch(x.Name).Contains(needle, StringComparison.Ordinal)).ToList();
        var ordered = matched
            .OrderBy(x => soldIds.Contains(x.Id) ? 0 : 1)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Id)
            .ToList();
        // Ô lọc hiện khi tenant có nhiều hơn giới hạn (đếm trên toàn bộ sản phẩm hoạt động) hoặc đang lọc.
        var filterVisible = active.Count > MaxProductOptions || needle.Length > 0;
        var options = ordered.Take(MaxProductOptions)
            .Select(x => new PortalProductOption { Id = x.Id, Name = x.Name }).ToList();

        var names = options.ToDictionary(x => x.Id, x => x.Name);
        var missing = items.Select(x => x.ProductId).Where(x => !names.ContainsKey(x)).Distinct().ToList();
        if (missing.Count > 0)
        {
            var extra = (await _productRepository.GetQueryableAsync()).Where(x => missing.Contains(x.Id));
            foreach (var p in await AsyncExecuter.ToListAsync(extra))
                names[p.Id] = p.Name;
        }

        var rows = items.Select(x => new PortalHarvestForecastRow
        {
            Id = x.Id,
            ProductName = names.TryGetValue(x.ProductId, out var n) ? n : "nông sản",
            ExpectedFrom = x.ExpectedFrom,
            ExpectedTo = x.ExpectedTo,
            EstimatedKg = x.EstimatedKg
        }).ToList();
        return (rows, options, filterVisible);
    }

    private const int MaxProductOptions = 300;
    private const int SoldProductLookbackDays = 365;
    private const int MaxProductQueryLength = 100;

    /// <summary>Chuẩn hoá để so khớp tên: bỏ dấu (kể cả đ/Đ), hạ chữ thường, cắt khoảng trắng. Độ dài q đã cắt ở ViewAsync.</summary>
    internal static string FoldForSearch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        var normalized = text.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
    }

    /// <summary>Giá hẹn Sent/Confirmed của nông dân, chưa quá HarvestTo (giờ VN), mới nhất trước.</summary>
    private async Task<List<PortalPriceCommitmentRow>> BuildPriceCommitmentRowsAsync(Guid farmerId, DateTime now)
    {
        var today = Arily.PriceBoard.PriceBoardManager.ToVnDate(now.ToUniversalTime());
        var query = (await _priceCommitmentRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId
                        && (x.Status == PriceCommitmentStatus.Sent || x.Status == PriceCommitmentStatus.Confirmed)
                        && x.HarvestTo >= today)
            .OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
            .Take(20);
        var items = await AsyncExecuter.ToListAsync(query);
        if (items.Count == 0)
            return new List<PortalPriceCommitmentRow>();

        var productIds = items.Select(x => x.ProductId).Distinct().ToList();
        var productQuery = (await _productRepository.GetQueryableAsync()).Where(x => productIds.Contains(x.Id));
        var names = (await AsyncExecuter.ToListAsync(productQuery)).ToDictionary(x => x.Id, x => x.Name);

        return items.Select(x => new PortalPriceCommitmentRow
        {
            Id = x.Id,
            ProductName = names.TryGetValue(x.ProductId, out var n) ? n : "nông sản",
            PricePerKg = x.PricePerKg,
            HarvestFrom = x.HarvestFrom,
            HarvestTo = x.HarvestTo,
            Confirmed = x.Status == PriceCommitmentStatus.Confirmed,
            ConfirmedAt = x.ConfirmedAt
        }).ToList();
    }

    /// <summary>Cursor opaque: Base64Url của "txTicks.createdTicks.id" của dòng cuối trang.</summary>
    public static string EncodeCursor(FarmerDebtLedger last)
    {
        var raw = $"{last.TransactionDate.Ticks}.{last.CreationTime.Ticks}.{last.Id:N}";
        return Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(raw))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Cursor hỏng/không hợp lệ → false (xem như trang đầu).</summary>
    public static bool TryParseCursor(string? cursor, out long txTicks, out long createdTicks, out Guid id)
    {
        txTicks = createdTicks = 0;
        id = Guid.Empty;
        if (string.IsNullOrEmpty(cursor) || cursor.Length > 200)
            return false;
        try
        {
            var b64 = cursor.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            var parts = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(b64)).Split('.');
            return parts.Length == 3
                && long.TryParse(parts[0], out txTicks) && txTicks > 0 && txTicks <= DateTime.MaxValue.Ticks
                && long.TryParse(parts[1], out createdTicks) && createdTicks > 0 && createdTicks <= DateTime.MaxValue.Ticks
                && Guid.TryParseExact(parts[2], "N", out id);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public const int MaxCreditStatementsPerDay = 5;

    private bool CreditStatementEnabled()
    {
        var config = LazyServiceProvider.LazyGetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        return bool.TryParse(config["App:CreditStatement:Enabled"], out var enabled) && enabled;
    }

    public async Task<CreditStatementFormResult> GetCreditStatementFormAsync(string? token, string? ip, string? userAgent)
    {
        // Tính năng tắt: 404 như chưa có endpoint, không kiểm link, không ghi log.
        if (!CreditStatementEnabled())
            return new CreditStatementFormResult { Status = FarmerLinkAccessResult.NotFound };

        return await WithValidLinkAsync(token, ip, userAgent,
            _ => Task.FromResult(new CreditStatementFormResult { Status = FarmerLinkAccessResult.Ok }),
            status => new CreditStatementFormResult { Status = status });
    }

    public async Task<CreditStatementIssueResult> IssueCreditStatementAsync(
        string? token, int months, bool consent, string? ip, string? userAgent)
    {
        if (!CreditStatementEnabled())
            return new CreditStatementIssueResult { Status = FarmerLinkAccessResult.NotFound };

        return await WithValidLinkAsync(token, ip, userAgent,
            async ctx =>
            {
                CreditStatementIssueResult Fail(CreditStatementIssueOutcome outcome)
                    => new() { Status = FarmerLinkAccessResult.Ok, Outcome = outcome };

                if (months != 3 && months != 6 && months != 12)
                    return Fail(CreditStatementIssueOutcome.InvalidPeriod);
                // Chưa tick đồng ý: không ghi gì cả.
                if (!consent)
                    return Fail(CreditStatementIssueOutcome.ConsentRequired);

                await _ledgerManager.AcquireFarmerLockAsync(ctx.Farmer.Id);

                var (dayStart, dayEnd) = VietnamDayRange(ctx.Now);
                var issuedToday = await AsyncExecuter.CountAsync(
                    (await _statementRepository.GetQueryableAsync())
                        .Where(x => x.FarmerId == ctx.Farmer.Id && x.IssuedAt >= dayStart && x.IssuedAt < dayEnd));
                if (issuedToday >= MaxCreditStatementsPerDay)
                    return Fail(CreditStatementIssueOutcome.TooManyPerDay);

                await _consentManager.GrantAsync(
                    ctx.Farmer.Id, ConsentPurpose.CreditStatement, ConsentChannel.WebLink, ConsentCollectedVia.Link,
                    null, null, "Nông dân tự đánh dấu: " + CreditStatementHtmlRenderer.ConsentText, null, Guid.NewGuid());

                var model = await BuildCreditStatementAsync(ctx.Farmer, months, ctx.Now);
                var payload = CreditStatementPayload.Build(model);
                var signature = _statementSigner.Sign(payload);
                model.VerificationCode = CreditStatementSigner.CodeOf(signature);

                var issue = new CreditStatementIssue(
                    GuidGenerator.Create(), CurrentTenant.Id, ctx.Farmer.Id, model.ReferenceNo,
                    model.PeriodFrom, model.PeriodTo, model.TotalGoodsAmount, model.TotalPaidAmount, model.EndingBalance,
                    CreditStatementSigner.Hash(payload), signature, model.IssuedAt);
                await _statementRepository.InsertAsync(issue, autoSave: true);
                model.ExpiresAt = issue.ExpiresAt;

                Logger.LogInformation("CreditStatement issued, months={Months}", months);
                return new CreditStatementIssueResult
                {
                    Status = FarmerLinkAccessResult.Ok,
                    Outcome = CreditStatementIssueOutcome.Ok,
                    Model = model
                };
            },
            status => new CreditStatementIssueResult { Status = status });
    }

    private DateTime VnDateStartUtc(DateOnly vnDate)
        => Clock.Normalize(DateTime.SpecifyKind(vnDate.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc));

    /// <summary>Số liệu theo tháng (giờ VN) của một nông dân: phiếu cân, tiền hàng, đã trả (thanh toán + ứng), số dư cuối tháng.</summary>
    private async Task<CreditStatementModel> BuildCreditStatementAsync(Farmer farmer, int months, DateTime now)
    {
        var today = Arily.PriceBoard.PriceBoardManager.ToVnDate(now.ToUniversalTime());
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-(months - 1));
        var rangeStart = VnDateStartUtc(firstMonth);
        var rangeEnd = VnDateStartUtc(new DateOnly(today.Year, today.Month, 1).AddMonths(1));

        var ticketQuery =
            from t in await _ticketRepository.GetQueryableAsync()
            join o in await _orderRepository.GetQueryableAsync() on t.PurchaseOrderId equals o.Id
            where o.FarmerId == farmer.Id && t.WeighedAt >= rangeStart && t.WeighedAt < rangeEnd
            select new { t.WeighedAt, t.PayableWeightKg, o.UnitPrice };
        var tickets = await AsyncExecuter.ToListAsync(ticketQuery);

        var paidQuery = (await _ledgerRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmer.Id
                        && (x.LedgerType == FarmerDebtLedgerType.Payment || x.LedgerType == FarmerDebtLedgerType.Advance)
                        && x.TransactionDate >= rangeStart && x.TransactionDate < rangeEnd)
            .Select(x => new { x.TransactionDate, x.Amount });
        var payments = await AsyncExecuter.ToListAsync(paidQuery);

        static DateOnly VnDateOf(DateTime d)
            => Arily.PriceBoard.PriceBoardManager.ToVnDate(
                d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : DateTime.SpecifyKind(d, DateTimeKind.Utc));

        var rows = new List<CreditStatementMonthRow>();
        for (var i = 0; i < months; i++)
        {
            var month = firstMonth.AddMonths(i);
            var monthEnd = VnDateStartUtc(month.AddMonths(1));
            var inMonthTickets = tickets.Where(x => { var d = VnDateOf(x.WeighedAt); return d.Year == month.Year && d.Month == month.Month; }).ToList();
            var inMonthPaid = payments.Where(x => { var d = VnDateOf(x.TransactionDate); return d.Year == month.Year && d.Month == month.Month; }).ToList();

            var balanceQuery = (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmer.Id && x.TransactionDate < monthEnd)
                .OrderByDescending(x => x.TransactionDate)
                .ThenByDescending(x => x.CreationTime)
                .ThenByDescending(x => x.Id)
                .Select(x => x.RunningBalance);
            var balance = await AsyncExecuter.FirstOrDefaultAsync(balanceQuery);

            rows.Add(new CreditStatementMonthRow
            {
                Year = month.Year,
                Month = month.Month,
                TicketCount = inMonthTickets.Count,
                PayableKg = inMonthTickets.Sum(x => x.PayableWeightKg),
                GoodsAmount = inMonthTickets.Sum(x => VndMoney.Round(x.PayableWeightKg * x.UnitPrice)),
                PaidAmount = inMonthPaid.Sum(x => Math.Abs(x.Amount)),
                EndBalance = balance
            });
        }

        string tenantName = "Arily";
        if (CurrentTenant.Id.HasValue)
        {
            var tenant = await _tenantStore.FindAsync(CurrentTenant.Id.Value);
            if (tenant != null && !string.IsNullOrWhiteSpace(tenant.Name))
                tenantName = tenant.Name;
        }

        var issuedAt = now.Kind == DateTimeKind.Local ? now.ToUniversalTime() : DateTime.SpecifyKind(now, DateTimeKind.Utc);
        return new CreditStatementModel
        {
            FarmerId = farmer.Id,
            ReferenceNo = $"ST-{today:yyyyMMdd}-{CreditStatementSigner.RandomSuffix()}",
            TenantName = tenantName,
            FarmerName = farmer.FullName,
            MaskedPhone = PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            PeriodFrom = firstMonth,
            PeriodTo = today,
            IssuedAt = issuedAt,
            ExpiresAt = issuedAt.AddDays(CreditStatementIssue.ValidDays),
            Rows = rows,
            TotalTicketCount = rows.Sum(x => x.TicketCount),
            TotalPayableKg = rows.Sum(x => x.PayableKg),
            TotalGoodsAmount = rows.Sum(x => x.GoodsAmount),
            TotalPaidAmount = rows.Sum(x => x.PaidAmount),
            EndingBalance = rows[^1].EndBalance
        };
    }

    /// <summary>"Nguyễn Văn An" → "Bác Nguyễn A."; chỉ họ + chữ cái đầu tên cuối.</summary>
    public static string FormatName(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return "Bác";
        if (parts.Length == 1)
            return "Bác " + parts[0][0] + ".";
        return "Bác " + parts[0] + " " + char.ToUpperInvariant(parts[^1][0]) + ".";
    }

    public static string KindLabel(FarmerDebtLedgerType type) => type switch
    {
        FarmerDebtLedgerType.Purchase => "Bán hàng",
        FarmerDebtLedgerType.Advance => "Ứng tiền",
        FarmerDebtLedgerType.LossAdjustment => "Trừ hao hụt",
        FarmerDebtLedgerType.Payment => "Đã trả",
        FarmerDebtLedgerType.Return => "Trả hàng",
        FarmerDebtLedgerType.Reversal => "Điều chỉnh",
        FarmerDebtLedgerType.DisputeAdjustment => "Điều chỉnh khiếu nại",
        _ => "Khác"
    };
}
