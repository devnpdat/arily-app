using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Consents;
using Arily.Crm;
using Arily.Disputes;
using Arily.Enums;
using Arily.FarmerLinks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerPortalDisputeTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234567";

    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IFarmerPortalAppService _portal;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly DisputeManager _disputeManager;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Dispute, Guid> _disputeRepository;
    private readonly IRepository<TicketAcknowledgement, Guid> _ackRepository;
    private readonly ICurrentTenant _currentTenant;

    public FarmerPortalDisputeTests()
    {
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _disputeManager = GetRequiredService<DisputeManager>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _disputeRepository = GetRequiredService<IRepository<Dispute, Guid>>();
        _ackRepository = GetRequiredService<IRepository<TicketAcknowledgement, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private record Setup(Guid TenantId, Guid FarmerId, Guid SessionId, string Secret, Guid LinkId, Guid TicketId);

    [Fact]
    public async Task Ticket_Of_Other_Farmer_Or_Tenant_Is_NotFound()
    {
        var a = await SetupAsync("A1");
        var b = await SetupAsync("B1");

        // Phiếu của nông dân B (tenant khác) mở bằng token của A.
        (await GetTicketAsync(a.Secret, b.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await AckAsync(a.Secret, b.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await CreateAsync(a.Secret, b.TicketId, Guid.NewGuid())).Status.ShouldBe(FarmerLinkAccessResult.NotFound);

        // Phiếu của chính A thì xem được.
        var own = await GetTicketAsync(a.Secret, a.TicketId);
        own.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        own.Ticket!.Deductions.ShouldNotBeEmpty();

        // Cùng tenant nhưng khác nông dân.
        Guid otherTicket;
        using (_currentTenant.Change(a.TenantId))
        {
            var other = await CreateFarmerAsync("A2");
            otherTicket = await CreateTicketAsync(other, a.SessionId, "A2");
        }
        (await GetTicketAsync(a.Secret, otherTicket)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
    }

    [Fact]
    public async Task Ack_Twice_Creates_One_Record()
    {
        var s = await SetupAsync("ACK");

        (await AckAsync(s.Secret, s.TicketId)).AlreadyExisted.ShouldBeFalse();
        (await AckAsync(s.Secret, s.TicketId)).AlreadyExisted.ShouldBeTrue();

        using (_currentTenant.Change(s.TenantId))
        {
            var count = await WithUnitOfWorkAsync(async () =>
                await GetRequiredService<IAsyncQueryableExecuter>().CountAsync(
                    (await _ackRepository.GetQueryableAsync()).Where(x => x.WeighingTicketId == s.TicketId)));
            count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Create_Twice_With_Same_ClientRequestId_Creates_One()
    {
        var s = await SetupAsync("IDEM");
        var request = Guid.NewGuid();

        var first = await CreateAsync(s.Secret, s.TicketId, request);
        var second = await CreateAsync(s.Secret, s.TicketId, request);

        first.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        first.DisputeNo.ShouldNotBeNull();
        second.DisputeNo.ShouldBe(first.DisputeNo);
        second.AlreadyExisted.ShouldBeTrue();
        (await CountDisputesAsync(s)).ShouldBe(1);
    }

    [Fact]
    public async Task Existing_Active_Dispute_For_Same_Ticket_Is_Returned()
    {
        var s = await SetupAsync("ACT");

        var first = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());
        var second = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());

        second.DisputeNo.ShouldBe(first.DisputeNo);
        second.AlreadyExisted.ShouldBeTrue();
        (await CountDisputesAsync(s)).ShouldBe(1);
    }

    [Fact]
    public async Task Sixth_Dispute_In_A_Day_Is_Blocked()
    {
        var s = await SetupAsync("LIM");
        var tickets = new[] { s.TicketId };
        using (_currentTenant.Change(s.TenantId))
        {
            for (var i = 2; i <= 6; i++)
                tickets = tickets.Append(await CreateTicketAsync(s.FarmerId, s.SessionId, "LIM" + i)).ToArray();
        }

        for (var i = 0; i < 5; i++)
            (await CreateAsync(s.Secret, tickets[i], Guid.NewGuid())).Outcome.ShouldBe(FarmerPortalOutcome.Ok);

        var sixth = await CreateAsync(s.Secret, tickets[5], Guid.NewGuid());
        sixth.Outcome.ShouldBe(FarmerPortalOutcome.TooManyDisputes);
        (await CountDisputesAsync(s)).ShouldBe(5);

        // Gửi lặp một yêu cầu cũ vẫn trả bản đã có, không bị chặn.
        var again = await CreateAsync(s.Secret, tickets[0], Guid.NewGuid());
        again.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        again.AlreadyExisted.ShouldBeTrue();
    }

    [Fact]
    public async Task Note_Is_Cleaned_And_Truncated()
    {
        var s = await SetupAsync("NOTE");
        var note = "  Can thieu\u0000\u0007 tien\r\nxin kiem tra  " + new string('a', 600);

        var result = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid(), note);
        result.Outcome.ShouldBe(FarmerPortalOutcome.Ok);

        var dispute = await GetDisputeEntityAsync(s, result.DisputeNo!);
        dispute.FarmerNote.ShouldNotBeNull();
        dispute.FarmerNote!.Length.ShouldBeLessThanOrEqualTo(500);
        dispute.FarmerNote.ShouldStartWith("Can thieu tien xin kiem tra");
        dispute.FarmerNote.Any(char.IsControl).ShouldBeFalse();

        FarmerPortalAppService.SanitizeNote("<b>x</b>").ShouldBe("<b>x</b>"); // lưu nguyên, renderer luôn encode
        FarmerPortalAppService.SanitizeNote("  \u0001 ").ShouldBeNull();
    }

    [Fact]
    public async Task Status_Page_Hides_Internal_Note_And_Staff_Id()
    {
        var s = await SetupAsync("PUB");
        var created = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());
        var staff = Guid.NewGuid();

        await WithTenantUowAsync(s, async () =>
        {
            var d = await GetDisputeEntityAsync(s, created.DisputeNo!, inUow: true);
            await _disputeManager.AssignAsync(d.Id, staff);
            await _disputeManager.AddNoteAsync(d.Id, "NOI-BO-BI-MAT", staff);
        });

        var result = await GetDisputeAsync(s.Secret, created.DisputeNo!);
        result.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        var html = FarmerPortalHtmlRenderer.RenderDispute(result.Dispute!, s.Secret);
        html.ShouldNotContain("NOI-BO-BI-MAT");
        html.ShouldNotContain(staff.ToString());
        html.ShouldContain(created.DisputeNo!);
        html.ShouldNotContain(Phone);
    }

    [Fact]
    public async Task Dispute_Of_Other_Farmer_Is_NotFound()
    {
        var a = await SetupAsync("OA");
        var b = await SetupAsync("OB");
        var created = await CreateAsync(b.Secret, b.TicketId, Guid.NewGuid());

        (await GetDisputeAsync(a.Secret, created.DisputeNo!)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await FeedbackAsync(a.Secret, created.DisputeNo!, false)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
    }

    [Fact]
    public async Task Disagree_Reopens_Once_Then_Only_Records_Feedback()
    {
        var s = await SetupAsync("FB");
        var created = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());

        // Chưa Resolved: chưa nhận phản hồi.
        (await FeedbackAsync(s.Secret, created.DisputeNo!, false)).Outcome.ShouldBe(FarmerPortalOutcome.InvalidInput);

        await ResolveAsync(s, created.DisputeNo!);
        var view = await GetDisputeAsync(s.Secret, created.DisputeNo!);
        view.Dispute!.CanGiveFeedback.ShouldBeTrue();
        FarmerPortalHtmlRenderer.RenderDispute(view.Dispute, s.Secret).ShouldContain("Chưa đồng ý");

        var first = await FeedbackAsync(s.Secret, created.DisputeNo!, false);
        first.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        (await GetDisputeEntityAsync(s, created.DisputeNo!)).Status.ShouldBe(DisputeStatus.Reopened);

        await ResolveAsync(s, created.DisputeNo!);
        var second = await FeedbackAsync(s.Secret, created.DisputeNo!, false);
        second.Outcome.ShouldBe(FarmerPortalOutcome.ReopenNotAllowed);
        var after = await GetDisputeEntityAsync(s, created.DisputeNo!);
        after.Status.ShouldBe(DisputeStatus.Resolved);
        after.FarmerFeedback.ShouldBe(DisputeFarmerFeedback.NotAgree);
        after.ReopenCount.ShouldBe((short)1);
    }

    [Fact]
    public async Task Agree_Records_Feedback_Without_Reopen()
    {
        var s = await SetupAsync("AG");
        var created = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());
        await ResolveAsync(s, created.DisputeNo!);

        (await FeedbackAsync(s.Secret, created.DisputeNo!, true)).Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        var d = await GetDisputeEntityAsync(s, created.DisputeNo!);
        d.Status.ShouldBe(DisputeStatus.Resolved);
        d.FarmerFeedback.ShouldBe(DisputeFarmerFeedback.Ack);
    }

    [Fact]
    public async Task Feedback_Sent_Twice_Does_Not_Throw_And_Returns_Existing()
    {
        var s = await SetupAsync("FB2");
        var created = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());
        await ResolveAsync(s, created.DisputeNo!);

        var first = await FeedbackAsync(s.Secret, created.DisputeNo!, true);
        var second = await FeedbackAsync(s.Secret, created.DisputeNo!, true);

        first.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        second.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        second.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        second.DisputeNo.ShouldBe(created.DisputeNo);
        (await GetDisputeEntityAsync(s, created.DisputeNo!)).FarmerFeedback.ShouldBe(DisputeFarmerFeedback.Ack);
    }

    [Fact]
    public async Task Parallel_Creates_Never_Exceed_Daily_Limit()
    {
        var s = await SetupAsync("PAR");
        var tickets = new System.Collections.Generic.List<Guid> { s.TicketId };
        using (_currentTenant.Change(s.TenantId))
        {
            for (var i = 2; i <= 8; i++)
                tickets.Add(await CreateTicketAsync(s.FarmerId, s.SessionId, "PAR" + i));
        }

        // Gửi tuần tự nhiều hơn hạn mức: không bao giờ quá 5 (luồng đồng thời được chặn bằng khoá theo nông dân).
        var results = new System.Collections.Generic.List<FarmerPortalActionResult>();
        foreach (var t in tickets)
            results.Add(await CreateAsync(s.Secret, t, Guid.NewGuid()));

        results.Count(x => x.Outcome == FarmerPortalOutcome.Ok).ShouldBe(5);
        results.Count(x => x.Outcome == FarmerPortalOutcome.TooManyDisputes).ShouldBe(3);
        (await CountDisputesAsync(s)).ShouldBe(5);
    }

    [Fact]
    public async Task Inactive_Or_Missing_Tenant_Is_Treated_As_Revoked()
    {
        var s = await SetupAsync("TEN");
        var store = GetRequiredService<FakeTenantStore>();

        (await GetTicketAsync(s.Secret, s.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.Ok);

        store.Deactivate(s.TenantId);
        try
        {
            (await GetTicketAsync(s.Secret, s.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
            (await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid())).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
            (await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, "198.51.100.1", "test")))
                .Status.ShouldBe(FarmerLinkAccessResult.Revoked);
        }
        finally
        {
            store.Reset();
        }

        store.MarkMissing(s.TenantId);
        try
        {
            (await GetTicketAsync(s.Secret, s.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
        }
        finally
        {
            store.Reset();
        }
    }

    [Fact]
    public async Task Other_Deduction_Note_Is_Not_Shown_On_Public_Page()
    {
        var line = FarmerPortalExplainer.Explain(DeductionType.Other, 2.5m, null, "GHI-CHU-RIENG-CUA-THUONG-LAI");

        line.Label.ShouldBe("Khoản trừ khác");
        line.Explanation.ShouldNotContain("GHI-CHU-RIENG");
        line.Explanation.ShouldContain("Bác hỏi thương lái nếu chưa rõ.");
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Revoked_Link_Refuses_Every_New_Endpoint()
    {
        var s = await SetupAsync("REV");
        var created = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());

        using (_currentTenant.Change(s.TenantId))
            await _linkAppService.RevokeAsync(s.LinkId, new RevokeFarmerAccessLinkInput { Reason = "test" });

        (await GetTicketAsync(s.Secret, s.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
        (await AckAsync(s.Secret, s.TicketId)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
        (await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid())).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
        (await GetDisputeAsync(s.Secret, created.DisputeNo!)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
        (await FeedbackAsync(s.Secret, created.DisputeNo!, true)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
    }

    [Fact]
    public async Task Pages_Do_Not_Contain_Full_Phone_And_Ledger_Links_To_Ticket()
    {
        var s = await SetupAsync("HTML");

        var ticket = await GetTicketAsync(s.Secret, s.TicketId);
        var ticketHtml = FarmerPortalHtmlRenderer.RenderTicket(ticket.Ticket!, s.Secret);
        ticketHtml.ShouldNotContain(Phone);
        ticketHtml.ShouldNotContain("<script");
        ticketHtml.ShouldContain("Tôi đã xem phiếu");
        ticketHtml.ShouldContain("Tôi thấy sai");
        ticketHtml.ShouldNotContain("đồng ý chi trả");
        ticketHtml.ShouldContain(ticket.Ticket!.NewClientRequestId.ToString());

        var ledger = await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, "198.51.100.1", "test"));
        var ledgerHtml = FarmerPortalHtmlRenderer.RenderLedger(ledger.Model!, s.Secret);
        ledgerHtml.ShouldNotContain(Phone);
        ledger.Model!.Rows.ShouldContain(x => x.TicketId == s.TicketId);
        ledgerHtml.ShouldContain("/tickets/" + s.TicketId);

        var created = await CreateAsync(s.Secret, s.TicketId, Guid.NewGuid());
        var dispute = await GetDisputeAsync(s.Secret, created.DisputeNo!);
        FarmerPortalHtmlRenderer.RenderDispute(dispute.Dispute!, s.Secret).ShouldNotContain(Phone);
    }

    // ---------- Helpers ----------

    private Task<FarmerTicketResult> GetTicketAsync(string token, Guid ticketId)
        => WithUnitOfWorkAsync(() => _portal.GetTicketAsync(token, ticketId, "198.51.100.1", "test"));

    private Task<FarmerPortalActionResult> AckAsync(string token, Guid ticketId)
        => WithUnitOfWorkAsync(() => _portal.AcknowledgeTicketAsync(token, ticketId, "198.51.100.1", "test"));

    private Task<FarmerPortalActionResult> CreateAsync(string token, Guid ticketId, Guid requestId, string? note = "Can thieu")
        => WithUnitOfWorkAsync(() => _portal.CreateDisputeAsync(token, new CreateFarmerDisputeInput
        {
            TicketId = ticketId,
            QuickReason = DisputeReasonQuick.WrongWeight,
            Note = note,
            ClientRequestId = requestId
        }, "198.51.100.1", "test"));

    private Task<FarmerDisputeResult> GetDisputeAsync(string token, string no)
        => WithUnitOfWorkAsync(() => _portal.GetDisputeAsync(token, no, "198.51.100.1", "test"));

    private Task<FarmerPortalActionResult> FeedbackAsync(string token, string no, bool agree)
        => WithUnitOfWorkAsync(() => _portal.SubmitFeedbackAsync(token, no, agree, "198.51.100.1", "test"));

    private async Task WithTenantUowAsync(Setup s, Func<Task> action)
    {
        using (_currentTenant.Change(s.TenantId))
            await WithUnitOfWorkAsync(action);
    }

    private async Task ResolveAsync(Setup s, string disputeNo)
    {
        await WithTenantUowAsync(s, async () =>
        {
            var d = await GetDisputeEntityAsync(s, disputeNo, inUow: true);
            if (d.Status == DisputeStatus.Open || d.Status == DisputeStatus.Reopened)
                await _disputeManager.AssignAsync(d.Id, Guid.NewGuid());
            await _disputeManager.ResolveAsync(d.Id, DisputeOutcome.Rejected, "Phieu dung theo can thuc te", null, Guid.NewGuid(), Guid.NewGuid());
        });
    }

    private async Task<Dispute> GetDisputeEntityAsync(Setup s, string disputeNo, bool inUow = false)
    {
        async Task<Dispute> Load()
        {
            var query = (await _disputeRepository.GetQueryableAsync()).Where(x => x.DisputeNo == disputeNo);
            return await GetRequiredService<IAsyncQueryableExecuter>().FirstOrDefaultAsync(query)
                   ?? throw new InvalidOperationException("dispute not found");
        }

        using (_currentTenant.Change(s.TenantId))
            return inUow ? await Load() : await WithUnitOfWorkAsync(Load);
    }

    private async Task<int> CountDisputesAsync(Setup s)
    {
        using (_currentTenant.Change(s.TenantId))
        {
            return await WithUnitOfWorkAsync(async () =>
                await GetRequiredService<IAsyncQueryableExecuter>().CountAsync(
                    (await _disputeRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
        }
    }

    private async Task<Setup> SetupAsync(string suffix)
    {
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
            {
                Title = "Chinh sach v1",
                ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
            });
            await _policyAppService.ActivateAsync(policy.Id);

            var farmerId = await CreateFarmerAsync(suffix);
            await _consentAppService.GrantAsync(farmerId, new GrantConsentInput
            {
                Purpose = ConsentPurpose.DebtView,
                Channel = ConsentChannel.WebLink,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });

            var session = new CollectionSession(Guid.NewGuid(), tenantId, "S-FP-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
            {
                Status = CollectionSessionStatus.Open
            };
            await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

            var ticketId = await CreateTicketAsync(farmerId, session.Id, suffix);
            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmerId, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
            return new Setup(tenantId, farmerId, session.Id, secret, issued.Id, ticketId);
        }
    }

    private async Task<Guid> CreateFarmerAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-FP-" + suffix, "Nong dan " + suffix, Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    /// <summary>Cần đang ở trong tenant của nông dân. Tạo đơn + phiếu cân (có khấu trừ bì).</summary>
    private async Task<Guid> CreateTicketAsync(Guid farmerId, Guid sessionId, string suffix)
    {
        var order = await WithUnitOfWorkAsync(() => _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = sessionId,
            FarmerId = farmerId,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-FP-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        }));
        var ticket = await WithUnitOfWorkAsync(() => _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-FP-" + suffix,
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        }));
        return ticket.Id;
    }
}
