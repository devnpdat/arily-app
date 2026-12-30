using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.FarmerLinks;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class CreditStatementTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234567";
    private const string FullName = "Nguyen Van Anh";
    private const string FlagKey = "App:CreditStatement:Enabled";

    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IFarmerPortalAppService _portal;
    private readonly ICreditStatementAppService _statements;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly FarmerDebtLedgerManager _ledgerManager;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<CreditStatementIssue, Guid> _issueRepository;
    private readonly IRepository<ConsentRecord, Guid> _consentRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IConfiguration _configuration;

    public CreditStatementTests()
    {
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _statements = GetRequiredService<ICreditStatementAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _ledgerManager = GetRequiredService<FarmerDebtLedgerManager>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _issueRepository = GetRequiredService<IRepository<CreditStatementIssue, Guid>>();
        _consentRepository = GetRequiredService<IRepository<ConsentRecord, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _configuration = GetRequiredService<IConfiguration>();
        SetFlag(true);
    }

    private record Setup(Guid TenantId, Guid FarmerId, string Secret);

    private void SetFlag(bool enabled) => _configuration[FlagKey] = enabled ? "true" : "false";

    [Fact]
    public async Task Feature_Off_Returns_NotFound()
    {
        var s = await SetupAsync("OFF");
        SetFlag(false);
        try
        {
            (await WithUnitOfWorkAsync(() => _portal.GetCreditStatementFormAsync(s.Secret, "198.51.100.1", "test")))
                .Status.ShouldBe(FarmerLinkAccessResult.NotFound);
            (await IssueAsync(s, 3, true)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
            (await CountIssuesAsync(s)).ShouldBe(0);
        }
        finally
        {
            SetFlag(true);
        }
    }

    [Fact]
    public async Task Missing_Consent_Issues_Nothing()
    {
        var s = await SetupAsync("NOC");

        var result = await IssueAsync(s, 3, false);

        result.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        result.Outcome.ShouldBe(CreditStatementIssueOutcome.ConsentRequired);
        (await CountIssuesAsync(s)).ShouldBe(0);
        (await CountConsentsAsync(s)).ShouldBe(0);
    }

    [Fact]
    public async Task Invalid_Period_Is_Rejected()
    {
        var s = await SetupAsync("PER");
        (await IssueAsync(s, 5, true)).Outcome.ShouldBe(CreditStatementIssueOutcome.InvalidPeriod);
        (await IssueAsync(s, 24, true)).Outcome.ShouldBe(CreditStatementIssueOutcome.InvalidPeriod);
        (await CountIssuesAsync(s)).ShouldBe(0);
    }

    [Fact]
    public async Task Issue_Creates_Consent_And_Issue_With_Correct_Hash()
    {
        var s = await SetupAsync("ISS");

        var result = await IssueAsync(s, 6, true);

        result.Outcome.ShouldBe(CreditStatementIssueOutcome.Ok);
        var model = result.Model!;
        model.ReferenceNo.ShouldMatch(@"^ST-\d{8}-[A-Z2-7]{8}$");
        model.Rows.Count.ShouldBe(6);
        (await CountConsentsAsync(s)).ShouldBe(1);

        var issue = await GetIssueAsync(s, model.ReferenceNo);
        issue.FarmerId.ShouldBe(s.FarmerId);
        issue.PayloadHash.ShouldBe(CreditStatementSigner.Hash(CreditStatementPayload.Build(model)));
        issue.ExpiresAt.ShouldBe(issue.IssuedAt.AddDays(90));
        issue.RevokedAt.ShouldBeNull();
        model.VerificationCode.ShouldBe(issue.Signature[..10]);

        var html = CreditStatementHtmlRenderer.RenderStatement(model);
        html.ShouldNotContain(Phone);
        html.ShouldContain(CreditStatementHtmlRenderer.Disclaimer);
        html.ShouldContain(model.ReferenceNo);
    }

    [Fact]
    public async Task Monthly_Figures_Match_Tickets_And_Payments()
    {
        var s = await SetupAsync("FIG");
        using (_currentTenant.Change(s.TenantId))
        {
            await WithUnitOfWorkAsync(() => _ledgerManager.PostAsync(
                s.FarmerId, FarmerDebtLedgerType.Payment, 300_000, null, "PAY-FIG-1", DateTime.UtcNow));
        }

        var result = await IssueAsync(s, 3, true);
        var m = result.Model!;

        // 1 phiếu: (100 - 2) kg x 12.500 = 1.225.000
        m.TotalTicketCount.ShouldBe(1);
        m.TotalPayableKg.ShouldBe(98m);
        m.TotalGoodsAmount.ShouldBe(1_225_000m);
        m.TotalPaidAmount.ShouldBe(300_000m);
        m.Rows.Sum(x => x.TicketCount).ShouldBe(1);
        m.Rows.Sum(x => x.PaidAmount).ShouldBe(300_000m);

        var lastBalance = await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(s.TenantId))
            {
                var q = (await _ledgerRepository.GetQueryableAsync())
                    .Where(x => x.FarmerId == s.FarmerId)
                    .OrderByDescending(x => x.TransactionDate).ThenByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
                    .Select(x => x.RunningBalance);
                return await GetRequiredService<IAsyncQueryableExecuter>().FirstOrDefaultAsync(q);
            }
        });
        m.EndingBalance.ShouldBe(lastBalance);
        m.Rows[^1].EndBalance.ShouldBe(lastBalance);
    }

    [Fact]
    public async Task Verify_Valid_And_Wrong_Code()
    {
        var s = await SetupAsync("VER");
        var model = (await IssueAsync(s, 3, true)).Model!;

        var ok = await WithUnitOfWorkAsync(() => _statements.VerifyAsync(model.ReferenceNo, model.VerificationCode));
        ok.Status.ShouldBe(CreditStatementVerifyStatus.Valid);
        ok.TotalGoodsAmount.ShouldBe(model.TotalGoodsAmount);
        ok.EndingBalance.ShouldBe(model.EndingBalance);

        var wrong = await WithUnitOfWorkAsync(() => _statements.VerifyAsync(model.ReferenceNo, "AAAAAAAAAA"));
        wrong.Status.ShouldBe(CreditStatementVerifyStatus.Invalid);
        wrong.TotalGoodsAmount.ShouldBeNull();

        (await WithUnitOfWorkAsync(() => _statements.VerifyAsync("ST-20260101-ZZZZZZZZ", model.VerificationCode)))
            .Status.ShouldBe(CreditStatementVerifyStatus.Invalid);
        (await WithUnitOfWorkAsync(() => _statements.VerifyAsync(null, null)))
            .Status.ShouldBe(CreditStatementVerifyStatus.Invalid);
    }

    [Fact]
    public async Task Verify_Expired_And_Revoked()
    {
        var s = await SetupAsync("EXP");
        var expiredModel = (await IssueAsync(s, 3, true)).Model!;
        var revokedModel = (await IssueAsync(s, 3, true)).Model!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(s.TenantId))
            {
                var issue = await GetIssueInUowAsync(expiredModel.ReferenceNo);
                typeof(CreditStatementIssue).GetProperty(nameof(CreditStatementIssue.ExpiresAt))!
                    .SetValue(issue, DateTime.UtcNow.AddDays(-1));
                await _issueRepository.UpdateAsync(issue, autoSave: true);
            }
        });
        (await WithUnitOfWorkAsync(() => _statements.VerifyAsync(expiredModel.ReferenceNo, expiredModel.VerificationCode)))
            .Status.ShouldBe(CreditStatementVerifyStatus.Expired);

        var revokedId = (await GetIssueAsync(s, revokedModel.ReferenceNo)).Id;
        using (_currentTenant.Change(s.TenantId))
        {
            await Should.ThrowAsync<Volo.Abp.BusinessException>(() => WithUnitOfWorkAsync(() =>
                _statements.RevokeAsync(revokedId, new RevokeCreditStatementInput { Reason = " " })));
            var dto = await WithUnitOfWorkAsync(() =>
                _statements.RevokeAsync(revokedId, new RevokeCreditStatementInput { Reason = "Nong dan yeu cau" }));
            dto.Status.ShouldBe(CreditStatementVerifyStatus.Revoked);
            var list = await WithUnitOfWorkAsync(() => _statements.GetListAsync(s.FarmerId));
            list.Count.ShouldBe(2);
        }
        (await WithUnitOfWorkAsync(() => _statements.VerifyAsync(revokedModel.ReferenceNo, revokedModel.VerificationCode)))
            .Status.ShouldBe(CreditStatementVerifyStatus.Revoked);
    }

    [Fact]
    public async Task Verify_Page_Has_No_Phone_And_No_Full_Name()
    {
        var s = await SetupAsync("PII");
        var model = (await IssueAsync(s, 3, true)).Model!;

        var result = await WithUnitOfWorkAsync(() => _statements.VerifyAsync(model.ReferenceNo, model.VerificationCode));
        var html = CreditStatementHtmlRenderer.RenderVerify(result);

        result.MaskedFarmerName.ShouldBe("N*** V*** A");
        html.ShouldContain("N*** V*** A");
        html.ShouldNotContain(Phone);
        html.ShouldNotContain(Phone[..3]);
        html.ShouldNotContain("Nguyen");
        html.ShouldNotContain("Anh");
        html.ShouldNotContain(FullName);
    }

    [Fact]
    public async Task Sixth_Statement_In_A_Day_Is_Rejected()
    {
        var s = await SetupAsync("LIM");

        for (var i = 0; i < 5; i++)
            (await IssueAsync(s, 3, true)).Outcome.ShouldBe(CreditStatementIssueOutcome.Ok);

        (await IssueAsync(s, 3, true)).Outcome.ShouldBe(CreditStatementIssueOutcome.TooManyPerDay);
        (await CountIssuesAsync(s)).ShouldBe(5);
    }

    // ---------- Helpers ----------

    private Task<CreditStatementIssueResult> IssueAsync(Setup s, int months, bool consent)
        => WithUnitOfWorkAsync(() => _portal.IssueCreditStatementAsync(s.Secret, months, consent, "198.51.100.1", "test"));

    private Task<CreditStatementIssue> GetIssueAsync(Setup s, string referenceNo)
        => WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(s.TenantId))
                return await GetIssueInUowAsync(referenceNo);
        });

    private async Task<CreditStatementIssue> GetIssueInUowAsync(string referenceNo)
    {
        var q = (await _issueRepository.GetQueryableAsync()).Where(x => x.ReferenceNo == referenceNo);
        return await GetRequiredService<IAsyncQueryableExecuter>().FirstOrDefaultAsync(q)
               ?? throw new InvalidOperationException("issue not found");
    }

    private async Task<int> CountIssuesAsync(Setup s)
    {
        using (_currentTenant.Change(s.TenantId))
            return await WithUnitOfWorkAsync(async () => await GetRequiredService<IAsyncQueryableExecuter>().CountAsync(
                (await _issueRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
    }

    private async Task<int> CountConsentsAsync(Setup s)
    {
        using (_currentTenant.Change(s.TenantId))
            return await WithUnitOfWorkAsync(async () => await GetRequiredService<IAsyncQueryableExecuter>().CountAsync(
                (await _consentRepository.GetQueryableAsync())
                    .Where(x => x.FarmerId == s.FarmerId && x.Purpose == ConsentPurpose.CreditStatement)));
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

            var farmer = new Farmer(Guid.NewGuid(), tenantId, "F-CS-" + suffix, FullName, Phone);
            await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
            await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.DebtView,
                Channel = ConsentChannel.WebLink,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });

            var session = new CollectionSession(Guid.NewGuid(), tenantId, "S-CS-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
            {
                Status = CollectionSessionStatus.Open
            };
            await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

            var order = await WithUnitOfWorkAsync(() => _orderAppService.CreateAsync(new CreatePurchaseOrderDto
            {
                SessionId = session.Id,
                FarmerId = farmer.Id,
                ProductId = Guid.NewGuid(),
                OrderNo = "PO-CS-" + suffix,
                PurchaseDate = DateTime.UtcNow,
                ExpectedQuantityKg = 100,
                UnitPrice = 12_500
            }));
            await WithUnitOfWorkAsync(() => _ticketAppService.CreateAsync(new CreateWeighingTicketDto
            {
                PurchaseOrderId = order.Id,
                TicketNo = "WT-CS-" + suffix,
                GrossWeightKg = 100,
                TareWeightKg = 2,
                WeighedAt = DateTime.UtcNow
            }));

            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmer.Id, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
            return new Setup(tenantId, farmer.Id, secret);
        }
    }
}
