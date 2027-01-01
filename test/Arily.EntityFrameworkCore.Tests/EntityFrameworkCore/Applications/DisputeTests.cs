using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Disputes;
using Arily.Enums;
using Arily.Finance;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class DisputeTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IDisputeAppService _disputeAppService;
    private readonly IWeighingDeductionLineAppService _lineAppService;
    private readonly DisputeManager _disputeManager;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IRepository<DeductionReason, Guid> _reasonRepository;
    private readonly IRepository<DisputeEvent, Guid> _eventRepository;
    private readonly IRepository<Dispute, Guid> _disputeRepository;

    public DisputeTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _disputeAppService = GetRequiredService<IDisputeAppService>();
        _lineAppService = GetRequiredService<IWeighingDeductionLineAppService>();
        _disputeManager = GetRequiredService<DisputeManager>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _reasonRepository = GetRequiredService<IRepository<DeductionReason, Guid>>();
        _eventRepository = GetRequiredService<IRepository<DisputeEvent, Guid>>();
        _disputeRepository = GetRequiredService<IRepository<Dispute, Guid>>();
    }

    // ---------- Dòng trừ (AC-02) ----------

    [Fact]
    public async Task DeductionLine_Requires_Valid_Reason()
    {
        var f = await CreateFarmerWithTicketAsync("L1");

        var ex = await Should.ThrowAsync<BusinessException>(() => _lineAppService.CreateAsync(
            new CreateWeighingDeductionLineDto { WeighingTicketId = f.TicketId, ReasonId = Guid.Empty, QuantityKg = 1, Amount = 1000 }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DeductionReasonRequired);

        ex = await Should.ThrowAsync<BusinessException>(() => _lineAppService.CreateAsync(
            new CreateWeighingDeductionLineDto { WeighingTicketId = f.TicketId, ReasonId = Guid.NewGuid(), QuantityKg = 1, Amount = 1000 }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DeductionReasonInvalid);
    }

    [Fact]
    public async Task DeductionLine_Other_Reason_Requires_Note_Of_5_Chars()
    {
        var f = await CreateFarmerWithTicketAsync("L2");
        var other = await CreateReasonAsync("OTHER", DeductionType.Other);

        var ex = await Should.ThrowAsync<BusinessException>(() => _lineAppService.CreateAsync(
            new CreateWeighingDeductionLineDto { WeighingTicketId = f.TicketId, ReasonId = other.Id, QuantityKg = 1, Amount = 1000, Note = "abc" }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DeductionOtherNoteTooShort);

        var line = await _lineAppService.CreateAsync(
            new CreateWeighingDeductionLineDto { WeighingTicketId = f.TicketId, ReasonId = other.Id, QuantityKg = 1, Amount = 1000, Note = "hu hong" });
        line.ReasonCode.ShouldBe("OTHER");

        (await _lineAppService.GetListAsync(f.TicketId)).Items.Count.ShouldBe(1);
        await _lineAppService.DeleteAsync(line.Id);
        (await _lineAppService.GetListAsync(f.TicketId)).Items.Count.ShouldBe(0);
    }

    // ---------- Tạo / trùng (AC-05) / mã KN ----------

    [Fact]
    public async Task Create_Should_Open_Dispute_With_Due_Date_And_Created_Event()
    {
        var f = await CreateFarmerWithTicketAsync("C1");

        var d = await CreateOnBehalfAsync(f);

        d.Status.ShouldBe(DisputeStatus.Open);
        d.DisputeNo.ShouldMatch(@"^KN-\d{4}-\d{6}$");
        d.PurchaseOrderId.ShouldBe(f.OrderId);
        (d.DueAt - d.OpenedAt).TotalHours.ShouldBe(48, 0.01);

        var events = await GetEventsAsync(d.Id);
        events.Count.ShouldBe(1);
        events[0].EventType.ShouldBe(DisputeEventType.Created);
    }

    [Fact]
    public async Task Create_Duplicate_For_Same_Subject_Returns_Existing_And_Codes_Are_Unique()
    {
        var f = await CreateFarmerWithTicketAsync("C2");
        var f2 = await CreateFarmerWithTicketAsync("C22");

        var d1 = await CreateOnBehalfAsync(f);
        var d1Again = await CreateOnBehalfAsync(f); // ClientRequestId khác, cùng subject
        d1Again.Id.ShouldBe(d1.Id);

        var d2 = await CreateOnBehalfAsync(f2);
        d2.DisputeNo.ShouldNotBe(d1.DisputeNo);

        // Cùng ClientRequestId → trả bản cũ
        var requestId = Guid.NewGuid();
        var f3 = await CreateFarmerWithTicketAsync("C23");
        var a = await CreateOnBehalfAsync(f3, requestId);
        var b = await CreateOnBehalfAsync(f3, requestId);
        b.Id.ShouldBe(a.Id);
    }

    [Fact]
    public async Task Same_ClientRequestId_For_Other_Farmer_Should_Not_Return_Other_Dispute()
    {
        var requestId = Guid.NewGuid();
        var fa = await CreateFarmerWithTicketAsync("CRA");
        var fb = await CreateFarmerWithTicketAsync("CRB");
        await CreateOnBehalfAsync(fa, requestId);

        var ex = await Should.ThrowAsync<BusinessException>(() => CreateOnBehalfAsync(fb, requestId));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DisputeClientRequestConflict);
    }

    [Fact]
    public async Task Create_With_Subject_Of_Another_Farmer_Should_Throw_NotFound()
    {
        var a = await CreateFarmerWithTicketAsync("C3");
        var b = await CreateFarmerWithTicketAsync("C32");

        await Should.ThrowAsync<EntityNotFoundException>(() => _disputeAppService.CreateOnBehalfAsync(
            new CreateDisputeOnBehalfDto
            {
                FarmerId = a.FarmerId,
                SubjectType = DisputeSubjectType.WeighingTicket,
                SubjectId = b.TicketId,
                QuickReason = DisputeReasonQuick.WrongWeight,
                ClientRequestId = Guid.NewGuid()
            }));
    }

    // ---------- Vòng đời (AC-08, AC-11) ----------

    [Fact]
    public async Task Lifecycle_Open_InReview_Resolved_Writes_Event_Each_Step()
    {
        var f = await CreateFarmerWithTicketAsync("V1");
        var d = await CreateOnBehalfAsync(f);

        var userId = Guid.NewGuid();
        var assigned = await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, userId));
        assigned.Status.ShouldBe(DisputeStatus.InReview);
        assigned.AssignedUserId.ShouldBe(userId);

        var resolved = await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Rejected,
            ResolutionNote = "Da kiem tra lai phieu can, dung so lieu."
        });
        resolved.Status.ShouldBe(DisputeStatus.Resolved);
        resolved.ResolvedAt.ShouldNotBeNull();

        var events = await GetEventsAsync(d.Id);
        events.Count.ShouldBeGreaterThanOrEqualTo(3);
        events.Select(e => e.EventType).ShouldContain(DisputeEventType.Created);
        events.Select(e => e.EventType).ShouldContain(DisputeEventType.Assigned);
        events.Select(e => e.EventType).ShouldContain(DisputeEventType.Resolved);
    }

    [Fact]
    public async Task Resolve_With_Short_Note_Or_From_Open_Should_Throw()
    {
        var f = await CreateFarmerWithTicketAsync("V2");
        var d = await CreateOnBehalfAsync(f);

        // Open → Resolved trực tiếp không hợp lệ
        var ex = await Should.ThrowAsync<BusinessException>(() => _disputeAppService.ResolveAsync(d.Id,
            new ResolveDisputeDto { Outcome = DisputeOutcome.Rejected, ResolutionNote = "Da kiem tra lai phieu can." }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DisputeInvalidStatusTransition);

        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));
        ex = await Should.ThrowAsync<BusinessException>(() => _disputeAppService.ResolveAsync(d.Id,
            new ResolveDisputeDto { Outcome = DisputeOutcome.Rejected, ResolutionNote = "ngan" }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DisputeResolutionNoteTooShort);
    }

    [Fact]
    public async Task Withdraw_From_Open_Should_Work()
    {
        var f = await CreateFarmerWithTicketAsync("V3");
        var d = await CreateOnBehalfAsync(f);

        var w = await WithUnitOfWorkAsync(() => _disputeManager.WithdrawAsync(d.Id, DisputeActorType.Farmer, null));
        w.Status.ShouldBe(DisputeStatus.Withdrawn);
    }

    // ---------- Sổ nợ (AC-10) ----------

    [Fact]
    public async Task Resolve_Accepted_Posts_Adjustment_Once()
    {
        var f = await CreateFarmerWithTicketAsync("A1");
        var d = await CreateOnBehalfAsync(f);
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));

        var requestId = Guid.NewGuid();
        var input = new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Accepted,
            ResolutionNote = "Tru bi qua tay, hoan lai tien.",
            AdjustmentAmount = 50_000,
            ClientRequestId = requestId
        };

        var r1 = await _disputeAppService.ResolveAsync(d.Id, input);
        var r2 = await _disputeAppService.ResolveAsync(d.Id, input); // lặp → không ghi lần 2

        r1.AdjustmentLedgerId.ShouldNotBeNull();
        r2.AdjustmentLedgerId.ShouldBe(r1.AdjustmentLedgerId);

        var rows = await GetRowsAsync(f.FarmerId);
        rows.Count.ShouldBe(2);
        var adj = rows.Single(x => x.LedgerType == FarmerDebtLedgerType.DisputeAdjustment);
        adj.Amount.ShouldBe(50_000);
        adj.RunningBalance.ShouldBe(1_275_000); // 1.225.000 + 50.000
        adj.ReferenceNo.ShouldBe($"DSP-{d.Id:N}");
    }

    [Fact]
    public async Task Resolve_Rejected_Or_Zero_Amount_Does_Not_Post_Ledger()
    {
        var f = await CreateFarmerWithTicketAsync("A2");
        var d = await CreateOnBehalfAsync(f);
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));

        var r = await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Rejected,
            ResolutionNote = "Khong dong y, so lieu dung.",
            AdjustmentAmount = 99_000
        });

        r.AdjustmentLedgerId.ShouldBeNull();
        (await GetRowsAsync(f.FarmerId)).Count.ShouldBe(1);

        var f2 = await CreateFarmerWithTicketAsync("A22");
        var d2 = await CreateOnBehalfAsync(f2);
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d2.Id, Guid.NewGuid()));
        var r2 = await _disputeAppService.ResolveAsync(d2.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Accepted,
            ResolutionNote = "Chap nhan nhung khong dieu chinh tien.",
            AdjustmentAmount = 0
        });
        r2.AdjustmentLedgerId.ShouldBeNull();
        (await GetRowsAsync(f2.FarmerId)).Count.ShouldBe(1);
    }

    // ---------- Resolve lại sau Reopen ----------

    private async Task<(Fixture F, DisputeDto D)> ResolveAcceptedAsync(string suffix, decimal amount)
    {
        var f = await CreateFarmerWithTicketAsync(suffix);
        var d = await CreateOnBehalfAsync(f);
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));
        await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Accepted,
            ResolutionNote = "Chap nhan khieu nai lan dau.",
            AdjustmentAmount = amount,
            ClientRequestId = Guid.NewGuid()
        });
        await WithUnitOfWorkAsync(() => _disputeManager.ReopenAsync(d.Id, DisputeActorType.Farmer, null, "chua du"));
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));
        return (f, d);
    }

    [Fact]
    public async Task ReResolve_Accepted_After_Reopen_Nets_Final_Total()
    {
        var (f, d) = await ResolveAcceptedAsync("RR1", 100_000);
        var requestId = Guid.NewGuid();
        var input = new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Accepted,
            ResolutionNote = "Dieu chinh lai tong cuoi cung.",
            AdjustmentAmount = 150_000,
            ClientRequestId = requestId
        };

        await _disputeAppService.ResolveAsync(d.Id, input);

        var rows = await GetRowsAsync(f.FarmerId);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Reversal).ShouldBe(1);
        rows.Last().RunningBalance.ShouldBe(1_225_000 + 150_000);
        rows.Where(x => x.LedgerType != FarmerDebtLedgerType.Purchase).Sum(x => x.Amount).ShouldBe(150_000);

        // (c) gọi lại cùng ClientRequestId: không ghi thêm dòng nào
        var countBefore = rows.Count;
        await _disputeAppService.ResolveAsync(d.Id, input);
        (await GetRowsAsync(f.FarmerId)).Count.ShouldBe(countBefore);
    }

    [Fact]
    public async Task ReResolve_Rejected_After_Accepted_Nets_Zero()
    {
        var (f, d) = await ResolveAcceptedAsync("RR2", 100_000);

        var r = await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Rejected,
            ResolutionNote = "Xem lai, khong dieu chinh nua.",
            ClientRequestId = Guid.NewGuid()
        });

        r.AdjustmentLedgerId.ShouldBeNull();
        var rows = await GetRowsAsync(f.FarmerId);
        rows.Where(x => x.LedgerType != FarmerDebtLedgerType.Purchase).Sum(x => x.Amount).ShouldBe(0);
        rows.Last().RunningBalance.ShouldBe(1_225_000);
    }

    // ---------- Seed lý do trừ ----------

    [Fact]
    public async Task Seed_Deduction_Reasons_Is_Idempotent()
    {
        var seeder = GetRequiredService<DeductionReasonDataSeedContributor>();

        await WithUnitOfWorkAsync(() => seeder.SeedAsync(new Volo.Abp.Data.DataSeedContext(null)));
        await WithUnitOfWorkAsync(() => seeder.SeedAsync(new Volo.Abp.Data.DataSeedContext(null)));

        var codes = await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                (await _reasonRepository.GetQueryableAsync()).Select(x => x.Code)));
        codes.OrderBy(x => x).ToList().ShouldBe(
            new List<string> { "IMPURITY", "MOISTURE", "OTHER", "QUALITY", "TARE_BAG" });
    }

    // ---------- Mở lại ----------

    [Fact]
    public async Task Reopen_Within_7_Days_Once_Only()
    {
        var f = await CreateFarmerWithTicketAsync("R1");
        var d = await CreateOnBehalfAsync(f);
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));
        await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Rejected,
            ResolutionNote = "Da kiem tra, khong thay sai lech."
        });

        var reopened = await WithUnitOfWorkAsync(() =>
            _disputeManager.ReopenAsync(d.Id, DisputeActorType.Farmer, null, "van chua dong y"));
        reopened.Status.ShouldBe(DisputeStatus.Reopened);
        reopened.ReopenCount.ShouldBe((short)1);

        // Reopened → InReview → Resolved, rồi mở lại lần 2 bị chặn
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));
        await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Rejected,
            ResolutionNote = "Xem xet lai van giu nguyen ket qua."
        });
        var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
            _disputeManager.ReopenAsync(d.Id, DisputeActorType.Farmer, null, "lan 2")));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DisputeReopenLimitReached);
    }

    [Fact]
    public void Reopen_After_7_Days_Should_Throw_On_Domain()
    {
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var dispute = Dispute.Create(Guid.NewGuid(), null, "KN-2026-000001", Guid.NewGuid(),
            DisputeSubjectType.WeighingTicket, Guid.NewGuid(), null, DisputeReasonQuick.WrongWeight, null,
            now, 48, Guid.NewGuid(), null, DisputeActorType.User, null, Guid.NewGuid(), out _);
        dispute.Assign(Guid.NewGuid(), now, Guid.NewGuid());
        dispute.Resolve(DisputeOutcome.Rejected, "Da kiem tra phieu can ky.", null, now, null, Guid.NewGuid());

        var ex = Should.Throw<BusinessException>(() =>
            dispute.Reopen(DisputeActorType.Farmer, null, "x", now.AddDays(8), 48, Guid.NewGuid()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DisputeReopenWindowExpired);
    }

    // ---------- SLA quá hạn (AC-09) ----------

    [Fact]
    public async Task MarkOverdue_Flags_But_Keeps_Status_And_Can_Still_Close()
    {
        var f = await CreateFarmerWithTicketAsync("O1");
        var d = await CreateOnBehalfAsync(f);

        // DueAt tính từ IClock.Now nên mốc "bây giờ" của test cũng lấy từ IClock.
        var clockNow = GetRequiredService<Volo.Abp.Timing.IClock>().Now;
        var marked = await WithUnitOfWorkAsync(() => _disputeManager.MarkOverdueAsync(clockNow.AddHours(49)));
        marked.ShouldBeGreaterThanOrEqualTo(1);
        // Gọi lại không đánh dấu lần 2
        (await WithUnitOfWorkAsync(() => _disputeManager.MarkOverdueAsync(clockNow.AddHours(50)))).ShouldBe(0);

        var got = await _disputeAppService.GetAsync(d.Id);
        got.IsOverdue.ShouldBeTrue();
        got.Status.ShouldBe(DisputeStatus.Open);

        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(d.Id, Guid.NewGuid()));
        var closed = await _disputeAppService.ResolveAsync(d.Id, new ResolveDisputeDto
        {
            Outcome = DisputeOutcome.Rejected,
            ResolutionNote = "Dong khieu nai tre han, giu ket qua."
        });
        closed.Status.ShouldBe(DisputeStatus.Resolved);
        closed.IsOverdue.ShouldBeTrue();
    }

    [Fact]
    public async Task Not_Due_Yet_Is_Not_Marked_Overdue()
    {
        var f = await CreateFarmerWithTicketAsync("O2");
        var d = await CreateOnBehalfAsync(f);

        await WithUnitOfWorkAsync(() => _disputeManager.MarkOverdueAsync(DateTime.UtcNow.AddHours(1)));

        (await _disputeAppService.GetAsync(d.Id)).IsOverdue.ShouldBeFalse();
    }

    // ---------- P1-12: Complete không bị chặn ----------

    [Fact]
    public async Task Complete_Order_Is_Allowed_With_Open_Dispute_And_Count_Is_Exposed()
    {
        var f = await CreateFarmerWithTicketAsync("P1");
        await CreateOnBehalfAsync(f);

        (await _orderAppService.GetAsync(f.OrderId)).OpenDisputeCount.ShouldBe(1);

        await _orderAppService.ConfirmAsync(f.OrderId);
        var completed = await _orderAppService.CompleteAsync(f.OrderId);

        completed.Status.ShouldBe(PurchaseOrderStatus.Completed);
        (await _orderAppService.GetAsync(f.OrderId)).OpenDisputeCount.ShouldBe(1);
    }

    // ---------- Helpers ----------

    private record Fixture(Guid FarmerId, Guid OrderId, Guid TicketId);

    private Task<DisputeDto> CreateOnBehalfAsync(Fixture f, Guid? requestId = null) =>
        _disputeAppService.CreateOnBehalfAsync(new CreateDisputeOnBehalfDto
        {
            FarmerId = f.FarmerId,
            SubjectType = DisputeSubjectType.WeighingTicket,
            SubjectId = f.TicketId,
            QuickReason = DisputeReasonQuick.WrongWeight,
            FarmerNote = "Can thieu",
            ClientRequestId = requestId ?? Guid.NewGuid()
        });

    private async Task<DeductionReason> CreateReasonAsync(string code, DeductionType type)
    {
        var reason = new DeductionReason(Guid.NewGuid(), null, code, type, "Ly do " + code, null, 1);
        await WithUnitOfWorkAsync(() => _reasonRepository.InsertAsync(reason));
        return reason;
    }

    private async Task<Fixture> CreateFarmerWithTicketAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "F-DSP-" + suffix, "Nong dan " + suffix, "09100" + Math.Abs(suffix.GetHashCode() % 100000).ToString("D5"));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), null, "S-DSP-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-DSP-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

        var ticket = await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-DSP-" + suffix,
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        });

        return new Fixture(farmer.Id, order.Id, ticket.Id);
    }

    private Task<List<DisputeEvent>> GetEventsAsync(Guid disputeId) =>
        WithUnitOfWorkAsync(async () =>
        {
            var query = (await _eventRepository.GetQueryableAsync())
                .Where(x => x.DisputeId == disputeId)
                .OrderBy(x => x.CreationTime);
            return await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(query);
        });

    private Task<List<FarmerDebtLedger>> GetRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
        {
            var query = (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime);
            return await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(query);
        });
}
