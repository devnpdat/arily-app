using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.FarmerLinks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerAccessLinkTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234123";

    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IFarmerPortalAppService _portalAppService;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerAccessLink, Guid> _linkRepository;
    private readonly IRepository<FarmerLinkAccessLog, Guid> _logRepository;
    private readonly FarmerDebtLedgerManager _ledgerManager;
    private readonly ICurrentTenant _currentTenant;

    public FarmerAccessLinkTests()
    {
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _portalAppService = GetRequiredService<IFarmerPortalAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _linkRepository = GetRequiredService<IRepository<FarmerAccessLink, Guid>>();
        _logRepository = GetRequiredService<IRepository<FarmerLinkAccessLog, Guid>>();
        _ledgerManager = GetRequiredService<FarmerDebtLedgerManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Issue_Without_Consent_Throws()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await CreateFarmerAsync("L1");
            var ex = await Should.ThrowAsync<BusinessException>(() => IssueAsync(farmerId));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerLinkNoConsent);
        }
    }

    [Fact]
    public async Task Issue_Is_Idempotent_And_Url_Returned_Only_Once()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L2");
            var request = Guid.NewGuid();

            var first = await IssueAsync(farmerId, request);
            first.Url.ShouldNotBeNull();
            var second = await IssueAsync(farmerId, request);

            second.Url.ShouldBeNull();
            second.Id.ShouldBe(first.Id);
            second.TokenPrefix.ShouldBe(first.TokenPrefix);
            (await _linkAppService.GetListAsync(farmerId)).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Valid_Token_Shows_Balance_And_Masked_Phone_Without_Full_Phone()
    {
        string secret;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L3", "Nguyen Van An");
            await PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 1_500_000m, "PO-1");
            await PostAsync(farmerId, FarmerDebtLedgerType.Payment, 250_000m, "PAY-1");
            secret = SecretOf(await IssueAsync(farmerId));
        }

        // Người xem ẩn danh: không có tenant hiện tại.
        var result = await ViewAsync(secret);

        result.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        result.Model!.BalanceVnd.ShouldBe(1_250_000m);
        result.Model.DisplayName.ShouldBe("Bác Nguyen A.");
        result.Model.MaskedPhone.ShouldNotContain(Phone);
        result.Model.Rows.Count.ShouldBe(2);

        var html = FarmerPortalHtmlRenderer.RenderLedger(result.Model, secret);
        html.ShouldNotContain(Phone);
        html.ShouldContain("1.250.000đ");
        html.ShouldNotContain("<script");
        System.Text.Encoding.UTF8.GetByteCount(html).ShouldBeLessThan(100 * 1024);
    }

    [Fact]
    public async Task Wrong_Token_Is_NotFound()
    {
        (await ViewAsync("short")).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await ViewAsync(FarmerAccessLinkManager.GenerateSecret())).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
    }

    [Fact]
    public async Task Wrong_Tokens_Do_Not_Write_Access_Log_Rows()
    {
        var dataFilter = GetRequiredService<Volo.Abp.Data.IDataFilter>();

        async Task<int> CountAllAsync()
        {
            using (dataFilter.Disable<Volo.Abp.MultiTenancy.IMultiTenant>())
                return await WithUnitOfWorkAsync(async () => (await _logRepository.GetListAsync()).Count);
        }

        var before = await CountAllAsync();
        for (var i = 0; i < 20; i++)
            (await ViewAsync(FarmerAccessLinkManager.GenerateSecret())).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await ViewAsync("short")).Status.ShouldBe(FarmerLinkAccessResult.NotFound);

        (await CountAllAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task Expired_Link_Is_Expired()
    {
        string secret;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L5");
            var issued = await IssueAsync(farmerId);
            secret = SecretOf(issued);
            await WithUnitOfWorkAsync(async () =>
            {
                var link = await _linkRepository.GetAsync(issued.Id);
                typeof(FarmerAccessLink).GetProperty(nameof(FarmerAccessLink.ExpiresAt), BindingFlags.Public | BindingFlags.Instance)!
                    .SetValue(link, DateTime.UtcNow.AddDays(-1));
                await _linkRepository.UpdateAsync(link);
            });
        }

        (await ViewAsync(secret)).Status.ShouldBe(FarmerLinkAccessResult.Expired);
    }

    [Fact]
    public async Task Revoked_Link_Is_Revoked()
    {
        string secret;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L6");
            var issued = await IssueAsync(farmerId);
            secret = SecretOf(issued);
            await _linkAppService.RevokeAsync(issued.Id, new RevokeFarmerAccessLinkInput { Reason = "test" });
        }

        (await ViewAsync(secret)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
    }

    [Fact]
    public async Task Withdrawing_DebtView_Consent_Revokes_All_Links()
    {
        string secret;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L7");
            var a = await IssueAsync(farmerId);
            await IssueAsync(farmerId);
            secret = SecretOf(a);

            var consents = await _consentAppService.GetListAsync(farmerId);
            var debtView = consents.Single(x => x.Purpose == ConsentPurpose.DebtView);
            await _consentAppService.RevokeAsync(farmerId, debtView.Id, new RevokeConsentInput { Via = ConsentCollectedVia.InApp });

            var links = await _linkAppService.GetListAsync(farmerId);
            links.Count.ShouldBe(2);
            links.ShouldAllBe(x => x.RevokedAt != null);
        }

        (await ViewAsync(secret)).Status.ShouldBe(FarmerLinkAccessResult.Revoked);
    }

    [Fact]
    public async Task Other_Tenant_Does_Not_See_Links()
    {
        Guid farmerId;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            farmerId = await SetupFarmerWithConsentAsync("L8");
            await IssueAsync(farmerId);
        }

        using (_currentTenant.Change(Guid.NewGuid()))
        {
            (await _linkAppService.GetListAsync(farmerId)).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Database_Stores_Only_Hash_Never_Secret()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L9");
            var issued = await IssueAsync(farmerId);
            var secret = SecretOf(issued);

            var link = await WithUnitOfWorkAsync(() => _linkRepository.GetAsync(issued.Id));
            link.TokenHash.ShouldBe(FarmerAccessLinkManager.ComputeHash(secret));
            link.TokenHash.ShouldNotContain(secret);
            link.TokenHash.Length.ShouldBe(64);
            link.TokenPrefix.ShouldBe(secret[..6]);
            secret.Length.ShouldBe(43);
        }
    }

    [Fact]
    public async Task Access_Is_Logged_Without_Raw_Ip_And_Counts_Increase()
    {
        string secret;
        Guid linkId;
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var farmerId = await SetupFarmerWithConsentAsync("L10");
            var issued = await IssueAsync(farmerId);
            secret = SecretOf(issued);
            linkId = issued.Id;
        }

        await WithUnitOfWorkAsync(() => _portalAppService.ViewAsync(secret, null, "203.0.113.7", new string('x', 200)));

        System.Collections.Generic.List<FarmerLinkAccessLog> logs;
        FarmerAccessLink link;
        using (_currentTenant.Change(tenantId))
        {
            logs = await WithUnitOfWorkAsync(async () =>
                (await _logRepository.GetListAsync()).Where(x => x.LinkId == linkId).ToList());
            link = await WithUnitOfWorkAsync(() => _linkRepository.GetAsync(linkId));
        }
        link.AccessCount.ShouldBe(1);
        logs.Count.ShouldBe(1);
        logs[0].Result.ShouldBe(FarmerLinkAccessResult.Ok);
        logs[0].IpHash.ShouldNotBeNull();
        logs[0].IpHash!.ShouldNotContain("203.0.113.7");
        logs[0].UserAgent!.Length.ShouldBeLessThanOrEqualTo(80);
    }

    [Fact]
    public async Task Balance_Direction_And_Wording_Follow_Sign()
    {
        string positive, negative, zero;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var f1 = await SetupFarmerWithConsentAsync("D1");
            await PostAsync(f1, FarmerDebtLedgerType.Purchase, 500_000m, "PO-D1");
            positive = SecretOf(await IssueAsync(f1));

            var f2 = await SetupFarmerWithConsentAsync("D2");
            await PostAsync(f2, FarmerDebtLedgerType.Advance, 300_000m, "ADV-D2");
            negative = SecretOf(await IssueAsync(f2));

            var f3 = await SetupFarmerWithConsentAsync("D3");
            await PostAsync(f3, FarmerDebtLedgerType.Purchase, 200_000m, "PO-D3");
            await PostAsync(f3, FarmerDebtLedgerType.Payment, 200_000m, "PAY-D3");
            zero = SecretOf(await IssueAsync(f3));
        }

        var p = (await ViewAsync(positive)).Model!;
        p.BalanceVnd.ShouldBe(500_000m);
        p.BalanceDirection.ShouldBe(FarmerBalanceDirection.TraderOwesFarmer);
        FarmerPortalHtmlRenderer.RenderLedger(p, positive).ShouldContain("Thương lái còn nợ bác");

        var n = (await ViewAsync(negative)).Model!;
        n.BalanceVnd.ShouldBe(-300_000m);
        n.BalanceDirection.ShouldBe(FarmerBalanceDirection.FarmerOwesTrader);
        FarmerPortalHtmlRenderer.RenderLedger(n, negative).ShouldContain("còn nợ thương lái");

        var z = (await ViewAsync(zero)).Model!;
        z.BalanceVnd.ShouldBe(0m);
        z.BalanceDirection.ShouldBe(FarmerBalanceDirection.Settled);
        FarmerPortalHtmlRenderer.RenderLedger(z, zero).ShouldContain("Đã thanh toán đủ");
    }

    [Fact]
    public async Task Keyset_Cursor_Pages_Without_Duplicates_Even_When_New_Row_Arrives()
    {
        string secret;
        Guid farmerId;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            farmerId = await SetupFarmerWithConsentAsync("K1");
            for (var i = 1; i <= 25; i++)
                await PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 1_000m * i, $"PO-K{i:00}");
            secret = SecretOf(await IssueAsync(farmerId));
        }

        var page1 = (await ViewAsync(secret)).Model!;
        page1.Rows.Count.ShouldBe(20);
        page1.NextCursor.ShouldNotBeNull();

        // Dòng mới nhất chèn sau khi đã lấy trang 1: không được làm lệch trang 2.
        using (_currentTenant.Change(await TenantOfAsync(farmerId)))
        {
            await PostAsync(farmerId, FarmerDebtLedgerType.Purchase, 9_000m, "PO-K99");
        }

        var page2 = (await WithUnitOfWorkAsync(() =>
            _portalAppService.ViewAsync(secret, page1.NextCursor, "198.51.100.1", "test"))).Model!;
        page2.Rows.Count.ShouldBe(5);
        page2.NextCursor.ShouldBeNull();
        var page1Refs = page1.Rows.Select(x => x.Ref).ToHashSet();
        page2.Rows.ShouldAllBe(x => !page1Refs.Contains(x.Ref));
        page2.Rows.Select(x => x.Ref).ShouldNotContain("PO-K99");

        // Cursor hỏng: coi như trang đầu, không ném lỗi.
        var bad = await WithUnitOfWorkAsync(() => _portalAppService.ViewAsync(secret, "abc", "198.51.100.1", "test"));
        bad.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        bad.Model!.Rows.Count.ShouldBe(20);
    }

    [Fact]
    public async Task Repeated_Views_Count_Each_Access()
    {
        string secret;
        Guid linkId;
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var farmerId = await SetupFarmerWithConsentAsync("C1");
            var issued = await IssueAsync(farmerId);
            secret = SecretOf(issued);
            linkId = issued.Id;
        }

        (await ViewAsync(secret)).Status.ShouldBe(FarmerLinkAccessResult.Ok);
        (await ViewAsync(secret)).Status.ShouldBe(FarmerLinkAccessResult.Ok);

        using (_currentTenant.Change(tenantId))
        {
            var link = await WithUnitOfWorkAsync(() => _linkRepository.GetAsync(linkId));
            link.AccessCount.ShouldBe(2);
        }
    }

    private async Task<Guid?> TenantOfAsync(Guid farmerId)
    {
        // Test dùng tenant hiện tại của scope gọi; helper này đọc tenant từ farmer đã tạo.
        using (_currentTenant.Change(null))
        {
            var f = await WithUnitOfWorkAsync(async () =>
            {
                using (GetRequiredService<Volo.Abp.Data.IDataFilter>().Disable<IMultiTenant>())
                    return await _farmerRepository.GetAsync(farmerId);
            });
            return f.TenantId;
        }
    }

    private Task<FarmerPortalResult> ViewAsync(string token)
        => WithUnitOfWorkAsync(() => _portalAppService.ViewAsync(token, null, "198.51.100.1", "test"));

    private Task<IssueFarmerAccessLinkResult> IssueAsync(Guid farmerId, Guid? requestId = null)
        => WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
            farmerId, new IssueFarmerAccessLinkInput { ClientRequestId = requestId ?? Guid.NewGuid() }));

    private static string SecretOf(IssueFarmerAccessLinkResult r) => r.Url!.Substring(r.Url.LastIndexOf('/') + 1);

    private Task PostAsync(Guid farmerId, FarmerDebtLedgerType type, decimal amount, string reference)
        => WithUnitOfWorkAsync(() => _ledgerManager.PostAsync(farmerId, type, amount, null, reference, DateTime.UtcNow));

    private async Task<Guid> SetupFarmerWithConsentAsync(string suffix, string? fullName = null)
    {
        var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
        {
            Title = "Chinh sach v1",
            ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
        });
        await _policyAppService.ActivateAsync(policy.Id);

        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-" + suffix, fullName ?? "Nong dan " + suffix, Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
        {
            Purpose = ConsentPurpose.DebtView,
            Channel = ConsentChannel.WebLink,
            CollectedVia = ConsentCollectedVia.InApp,
            ClientRequestId = Guid.NewGuid()
        });
        return farmer.Id;
    }

    private async Task<Guid> CreateFarmerAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-" + suffix, "Nong dan " + suffix, Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }
}
