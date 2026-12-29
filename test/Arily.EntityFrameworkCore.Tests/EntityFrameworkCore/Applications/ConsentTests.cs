using System;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Crm;
using Arily.Crm.Farmers;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class ConsentTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IConsentChecker _checker;
    private readonly IFarmerAppService _farmerAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly ICurrentTenant _currentTenant;

    public ConsentTests()
    {
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _checker = GetRequiredService<IConsentChecker>();
        _farmerAppService = GetRequiredService<IFarmerAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Grant_Then_Revoke_Then_Grant_Again_Reflects_Immediately()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await CreateCurrentPolicyAsync();
            var farmerId = await CreateFarmerAsync("C1");

            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeFalse();

            var granted = await _consentAppService.GrantAsync(farmerId, NewGrant());
            granted.IsEffective.ShouldBeTrue();
            // Gọi 2 lần để cache giữ true.
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeTrue();
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeTrue();

            var revoked = await _consentAppService.RevokeAsync(farmerId, granted.Id, new RevokeConsentInput { Via = ConsentCollectedVia.InApp });
            revoked.WithdrawnAt.ShouldNotBeNull();
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeFalse();

            var again = await _consentAppService.GrantAsync(farmerId, NewGrant());
            again.Id.ShouldNotBe(granted.Id);
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeTrue();

            // Kênh khác không bị ảnh hưởng.
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.SmsBrandname)).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Grant_Is_Idempotent_By_ClientRequestId_And_By_Effective_Record()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await CreateCurrentPolicyAsync();
            var farmerId = await CreateFarmerAsync("C2");

            var input = NewGrant();
            var first = await _consentAppService.GrantAsync(farmerId, input);
            var second = await _consentAppService.GrantAsync(farmerId, input);
            second.Id.ShouldBe(first.Id);

            // Request mới nhưng đã có bản hiệu lực cùng (mục đích, kênh) → trả bản cũ.
            var third = await _consentAppService.GrantAsync(farmerId, NewGrant());
            third.Id.ShouldBe(first.Id);

            (await _consentAppService.GetListAsync(farmerId)).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Grant_Without_Current_Policy_Throws()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await CreateFarmerAsync("C3");

            var ex = await Should.ThrowAsync<BusinessException>(() => _consentAppService.GrantAsync(farmerId, NewGrant()));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.ConsentNoCurrentPolicy);
        }
    }

    [Fact]
    public async Task Grant_For_Farmer_Of_Other_Tenant_Is_Not_Found()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid farmerId;
        using (_currentTenant.Change(tenantA))
        {
            await CreateCurrentPolicyAsync();
            farmerId = await CreateFarmerAsync("C4");
        }

        using (_currentTenant.Change(tenantB))
        {
            await CreateCurrentPolicyAsync();
            await Should.ThrowAsync<EntityNotFoundException>(() => _consentAppService.GrantAsync(farmerId, NewGrant()));
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Farmer_Phone_Is_Masked_Without_Permission_And_Clear_With_Permission()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await CreateFarmerAsync("C5", "0901234123");

            (await _farmerAppService.GetAsync(farmerId)).PhoneNumber.ShouldBe("0901234123");

            DenyPermissionAuthorizationService.DenyViewFullPhone = true;
            try
            {
                (await _farmerAppService.GetAsync(farmerId)).PhoneNumber.ShouldBe("090****123");
            }
            finally
            {
                DenyPermissionAuthorizationService.DenyViewFullPhone = false;
            }

            // Cache vẫn giữ SĐT đầy đủ cho người có quyền.
            (await _farmerAppService.GetAsync(farmerId)).PhoneNumber.ShouldBe("0901234123");
        }
    }

    [Fact]
    public async Task Revoke_In_Separate_Uow_Makes_Cached_True_Become_False_Immediately()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await CreateCurrentPolicyAsync();
            var farmerId = await CreateFarmerAsync("C6");
            var granted = await WithUnitOfWorkAsync(() => _consentAppService.GrantAsync(farmerId, NewGrant()));

            // Đọc trước để cache giữ true.
            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeTrue();

            // Rút trong UoW riêng, rồi hỏi lại ở UoW khác.
            await WithUnitOfWorkAsync(() => _consentAppService.RevokeAsync(
                farmerId, granted.Id, new RevokeConsentInput { Via = ConsentCollectedVia.InApp }));

            (await HasConsentAsync(farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData(ConsentCollectedVia.Paper)]
    [InlineData(ConsentCollectedVia.Verbal)]
    public async Task Grant_Paper_Or_Verbal_Requires_Evidence(ConsentCollectedVia via)
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await CreateCurrentPolicyAsync();
            var farmerId = await CreateFarmerAsync("C7" + (int)via);

            var noEvidence = NewGrant();
            noEvidence.CollectedVia = via;
            var ex = await Should.ThrowAsync<BusinessException>(() => _consentAppService.GrantAsync(farmerId, noEvidence));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.ConsentEvidenceRequired);

            var withNote = NewGrant();
            withNote.CollectedVia = via;
            withNote.EvidenceNote = "Phieu giay so 12";
            (await _consentAppService.GrantAsync(farmerId, withNote)).IsEffective.ShouldBeTrue();
        }
    }

    // ConsentChecker là domain service, không tự mở UoW; nơi gọi thật (app service/job) đã có UoW.
    private Task<bool> HasConsentAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
        => WithUnitOfWorkAsync(() => _checker.HasConsentAsync(farmerId, purpose, channel));

    private async Task CreateCurrentPolicyAsync()
    {
        var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
        {
            Title = "Chinh sach v1",
            ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
        });
        await _policyAppService.ActivateAsync(policy.Id);
    }

    private async Task<Guid> CreateFarmerAsync(string suffix, string? phone = null)
    {
        var farmer = new Farmer(
            Guid.NewGuid(), _currentTenant.Id, "F-" + suffix, "Nong dan " + suffix,
            phone ?? "09" + Random.Shared.Next(10_000_000, 99_999_999));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    private static GrantConsentInput NewGrant() => new()
    {
        Purpose = ConsentPurpose.TicketNotification,
        Channel = ConsentChannel.ZaloZns,
        CollectedVia = ConsentCollectedVia.InApp,
        ClientRequestId = Guid.NewGuid()
    };
}
