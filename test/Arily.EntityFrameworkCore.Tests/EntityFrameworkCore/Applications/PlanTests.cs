using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Enums;
using Arily.Plans;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class PlanTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ICurrentTenant _currentTenant;
    private readonly PlanLimitChecker _checker;
    private readonly IPlanAppService _planAppService;
    private readonly ISignupAppService _signupAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IIdentityUserAppService _userAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;

    public PlanTests()
    {
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _checker = GetRequiredService<PlanLimitChecker>();
        _planAppService = GetRequiredService<IPlanAppService>();
        _signupAppService = GetRequiredService<ISignupAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _userAppService = GetRequiredService<IIdentityUserAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
    }

    [Fact]
    public void Presets_Are_Found_By_Name_Ignoring_Case()
    {
        ArilyPlans.Find("trial")!.ShouldBe(ArilyPlans.Trial);
        ArilyPlans.Find(" PRO ")!.ShouldBe(ArilyPlans.Pro);
        ArilyPlans.Find("gold").ShouldBeNull();
    }

    [Fact]
    public async Task Host_Is_Unlimited_And_Exempt()
    {
        var plan = await _planAppService.GetCurrentAsync();
        plan.IsHost.ShouldBeTrue();
        plan.MaxUsers.ShouldBe(ArilyFeatures.Unlimited);
        plan.MaxPurchaseTicketsPerMonth.ShouldBe(ArilyFeatures.Unlimited);

        var (_, orderId) = await CreateFarmerAndOrderAsync("H1", null);
        await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-PLAN-H1"));
        await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-PLAN-H2"));
    }

    [Fact]
    public async Task Tenant_Without_FeatureValues_Gets_Default_Pro_Plan()
    {
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var plan = await _planAppService.GetCurrentAsync();
            plan.IsHost.ShouldBeFalse();
            plan.Plan.ShouldBe(ArilyPlanNames.Pro);
            plan.MaxUsers.ShouldBe(ArilyPlans.Pro.MaxUsers);
        }
    }

    [Fact]
    public async Task Tenant_Is_Blocked_After_Monthly_Ticket_Limit_But_Replay_Is_Allowed()
    {
        var tenantId = Guid.NewGuid();
        await SetPlanAsync(tenantId, new ArilyPlanPreset("Custom", 10, 1, 1, true));

        using (_currentTenant.Change(tenantId))
        {
            var (_, orderId) = await CreateFarmerAndOrderAsync("L1", tenantId);

            var first = NewTicket(orderId, "WT-PLAN-L1", "req-plan-1");
            await _ticketAppService.CreateAsync(first);

            // Gửi lại cùng ClientRequestId: trả phiếu cũ, không bị tính vào hạn mức.
            var replay = await _ticketAppService.CreateAsync(first);
            replay.TicketNo.ShouldBe("WT-PLAN-L1");

            var ex = await Should.ThrowAsync<BusinessException>(() =>
                _ticketAppService.CreateAsync(NewTicket(orderId, "WT-PLAN-L2", "req-plan-2")));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PlanMaxTicketsReached);

            var usage = await _planAppService.GetCurrentAsync();
            usage.UsedTicketsThisMonth.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Unlimited_Ticket_Plan_Does_Not_Block()
    {
        var tenantId = Guid.NewGuid();
        await SetPlanAsync(tenantId, new ArilyPlanPreset("Custom", 10, ArilyFeatures.Unlimited, 1, true));

        using (_currentTenant.Change(tenantId))
        {
            var (_, orderId) = await CreateFarmerAndOrderAsync("U1", tenantId);
            await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-PLAN-U1"));
            await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-PLAN-U2"));
        }
    }

    [Fact]
    public async Task Plan_Of_One_Tenant_Does_Not_Affect_Another()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await SetPlanAsync(a, ArilyPlans.Trial);
        await SetPlanAsync(b, ArilyPlans.Basic);

        using (_currentTenant.Change(a))
            (await _planAppService.GetCurrentAsync()).Plan.ShouldBe(ArilyPlanNames.Trial);
        using (_currentTenant.Change(b))
            (await _planAppService.GetCurrentAsync()).Plan.ShouldBe(ArilyPlanNames.Basic);
    }

    [Fact]
    public async Task Tenant_Is_Blocked_At_MaxUsers_When_Creating_Users()
    {
        var tenantId = Guid.NewGuid();
        await SetPlanAsync(tenantId, new ArilyPlanPreset("Custom", 1, 100, 1, true));

        using (_currentTenant.Change(tenantId))
        {
            await _userAppService.CreateAsync(NewUser("plan_user1"));

            var ex = await Should.ThrowAsync<BusinessException>(() => _userAppService.CreateAsync(NewUser("plan_user2")));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PlanMaxUsersReached);
        }
    }

    [Fact]
    public async Task Tenant_Is_Blocked_At_MaxUsers_When_Self_Registering()
    {
        var tenantId = Guid.NewGuid();
        await SetPlanAsync(tenantId, new ArilyPlanPreset("Custom", 1, 100, 1, true));
        var account = GetRequiredService<Volo.Abp.Account.IAccountAppService>();

        using (_currentTenant.Change(tenantId))
        {
            await account.RegisterAsync(NewRegister("plan_reg1"));

            var ex = await Should.ThrowAsync<BusinessException>(() => account.RegisterAsync(NewRegister("plan_reg2")));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PlanMaxUsersReached);
            ex.Data["Max"].ShouldBe(1);
        }
    }

    [Fact]
    public async Task Export_Is_Blocked_When_Plan_Has_No_ExcelExport()
    {
        var tenantId = Guid.NewGuid();
        await SetPlanAsync(tenantId, ArilyPlans.Trial);
        var ledger = GetRequiredService<Arily.Finance.BusinessLedger.IBusinessLedgerAppService>();

        using (_currentTenant.Change(tenantId))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => _checker.EnsureCanExportAsync());
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PlanExportNotAllowed);

            var viaService = await Should.ThrowAsync<BusinessException>(() =>
                ledger.ExportCsvAsync(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));
            viaService.Code.ShouldBe(ArilyDomainErrorCodes.PlanExportNotAllowed);
        }
    }

    [Fact]
    public async Task Export_Is_Allowed_For_Host_Basic_And_Default_Tenant()
    {
        await _checker.EnsureCanExportAsync();

        var basic = Guid.NewGuid();
        await SetPlanAsync(basic, ArilyPlans.Basic);
        var ledger = GetRequiredService<Arily.Finance.BusinessLedger.IBusinessLedgerAppService>();
        using (_currentTenant.Change(basic))
        {
            await _checker.EnsureCanExportAsync();
            (await WithUnitOfWorkAsync(() =>
                ledger.ExportCsvAsync(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)))).ShouldNotBeNull();
        }

        // Tenant tạo trước W-15 (không có FeatureValues) dùng mặc định Pro: được xuất.
        using (_currentTenant.Change(Guid.NewGuid()))
            await _checker.EnsureCanExportAsync();
    }

    [Fact]
    public async Task Host_Can_Create_Users_Beyond_Any_Limit()
    {
        await _userAppService.CreateAsync(NewUser("plan_host1"));
        await _userAppService.CreateAsync(NewUser("plan_host2"));
    }

    [Fact]
    public async Task SetTenantPlan_Rejects_Tenant_Caller_Unknown_Plan_And_Unknown_Tenant()
    {
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                _planAppService.SetTenantPlanAsync(tenantId, new SetTenantPlanInput { Plan = "Pro" }));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PlanHostOnly);
        }

        var bad = await Should.ThrowAsync<BusinessException>(() =>
            _planAppService.SetTenantPlanAsync(Guid.NewGuid(), new SetTenantPlanInput { Plan = "Gold" }));
        bad.Code.ShouldBe(ArilyDomainErrorCodes.PlanNotFound);

        var missing = await Should.ThrowAsync<BusinessException>(() =>
            _planAppService.SetTenantPlanAsync(Guid.NewGuid(), new SetTenantPlanInput { Plan = "Pro" }));
        missing.Code.ShouldBe(ArilyDomainErrorCodes.PlanTenantNotFound);
    }

    [Fact]
    public async Task SetTenantPlan_Is_Denied_For_Host_User_Without_ManageFeatures()
    {
        var tenantId = await CreateTenantAsync("plan-deny");

        DenyPermissionAuthorizationService.DenyPolicy = TenantManagementPermissions.Tenants.ManageFeatures;
        try
        {
            await Should.ThrowAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
                _planAppService.SetTenantPlanAsync(tenantId, new SetTenantPlanInput { Plan = "Basic" }));
        }
        finally
        {
            DenyPermissionAuthorizationService.DenyPolicy = null;
        }

        using (_currentTenant.Change(tenantId))
            (await _planAppService.GetCurrentAsync()).Plan.ShouldNotBe(ArilyPlanNames.Basic);
    }

    [Fact]
    public async Task Host_Can_Upgrade_Existing_Tenant()
    {
        var tenantId = await CreateTenantAsync("plan-upg");

        var result = await _planAppService.SetTenantPlanAsync(tenantId, new SetTenantPlanInput { Plan = "basic" });
        result.Plan.ShouldBe(ArilyPlanNames.Basic);

        using (_currentTenant.Change(tenantId))
        {
            var plan = await _planAppService.GetCurrentAsync();
            plan.Plan.ShouldBe(ArilyPlanNames.Basic);
            plan.MaxUsers.ShouldBe(ArilyPlans.Basic.MaxUsers);
            plan.ExcelExport.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Signup_Creates_Tenant_Admin_With_Phone_And_Trial_Plan()
    {
        var result = await _signupAppService.SignupAsync(new SignupInput
        {
            CompanyName = "Công ty Cà phê Đắk Lắk",
            Email = "owner@example.com",
            Phone = "0912 345 678",
            Password = "1q2w3E*"
        });

        result.Plan.ShouldBe(ArilyPlanNames.Trial);
        result.TenantName.ShouldStartWith("cong-ty-ca-phe-dak-lak-");

        var tenant = await WithUnitOfWorkAsync(() =>
            GetRequiredService<ITenantRepository>().FindByNameAsync(
                GetRequiredService<ITenantNormalizer>().NormalizeName(result.TenantName)));
        tenant.ShouldNotBeNull();

        using (_currentTenant.Change(tenant!.Id))
        {
            var plan = await _planAppService.GetCurrentAsync();
            plan.Plan.ShouldBe(ArilyPlanNames.Trial);
            plan.MaxUsers.ShouldBe(ArilyPlans.Trial.MaxUsers);

            var users = await WithUnitOfWorkAsync(async () =>
                await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                    (await GetRequiredService<IRepository<IdentityUser, Guid>>().GetQueryableAsync())));
            var admin = users.Single(x => x.UserName == "admin");
            admin.PhoneNumber.ShouldBe("+84912345678");
            admin.Email.ShouldBe("owner@example.com");
        }
    }

    [Fact]
    public async Task Signup_Rejects_Duplicate_Phone_Or_Email_Across_Tenants()
    {
        await _signupAppService.SignupAsync(new SignupInput
        {
            CompanyName = "Dup One", Email = "dup@example.com", Phone = "0987654321", Password = "1q2w3E*"
        });

        var samePhone = await Should.ThrowAsync<BusinessException>(() => _signupAppService.SignupAsync(new SignupInput
        {
            CompanyName = "Dup Two", Email = "other@example.com", Phone = "+84 987 654 321", Password = "1q2w3E*"
        }));
        samePhone.Code.ShouldBe(ArilyDomainErrorCodes.SignupAlreadyRegistered);

        var sameEmail = await Should.ThrowAsync<BusinessException>(() => _signupAppService.SignupAsync(new SignupInput
        {
            CompanyName = "Dup Three", Email = "DUP@example.com", Phone = "0977111222", Password = "1q2w3E*"
        }));
        sameEmail.Code.ShouldBe(ArilyDomainErrorCodes.SignupAlreadyRegistered);
    }

    [Fact]
    public async Task Signup_Rejects_Invalid_Phone_And_Email()
    {
        var phone = await Should.ThrowAsync<BusinessException>(() => _signupAppService.SignupAsync(new SignupInput
        {
            CompanyName = "Bad Phone", Email = "a@example.com", Phone = "12345", Password = "1q2w3E*"
        }));
        phone.Code.ShouldBe(ArilyDomainErrorCodes.SignupPhoneInvalid);

        var email = await Should.ThrowAsync<BusinessException>(() => _signupAppService.SignupAsync(new SignupInput
        {
            CompanyName = "Bad Email", Email = "not-an-email", Phone = "0912345678", Password = "1q2w3E*"
        }));
        email.Code.ShouldBe(ArilyDomainErrorCodes.SignupEmailInvalid);
    }

    private Task SetPlanAsync(Guid tenantId, ArilyPlanPreset preset) =>
        WithUnitOfWorkAsync(() => _checker.SetPlanAsync(tenantId, preset));

    private async Task<Guid> CreateTenantAsync(string name)
    {
        var tenant = await WithUnitOfWorkAsync(async () =>
        {
            var t = await GetRequiredService<ITenantManager>().CreateAsync(name);
            return await GetRequiredService<ITenantRepository>().InsertAsync(t, autoSave: true);
        });
        return tenant.Id;
    }

    private static IdentityUserCreateDto NewUser(string userName) => new()
    {
        UserName = userName,
        Email = userName + "@example.com",
        Password = "1q2w3E*"
    };

    private static Volo.Abp.Account.RegisterDto NewRegister(string userName) => new()
    {
        AppName = "Arily",
        UserName = userName,
        EmailAddress = userName + "@example.com",
        Password = "1q2w3E*"
    };

    private static CreateWeighingTicketDto NewTicket(Guid orderId, string ticketNo, string? requestId = null) => new()
    {
        PurchaseOrderId = orderId,
        TicketNo = ticketNo,
        GrossWeightKg = 100,
        TareWeightKg = 2,
        WeighedAt = DateTime.UtcNow,
        ClientRequestId = requestId
    };

    private async Task<(Guid FarmerId, Guid OrderId)> CreateFarmerAndOrderAsync(string suffix, Guid? tenantId)
    {
        var farmer = new Farmer(Guid.NewGuid(), tenantId, "F-PLAN-" + suffix, "Nong dan " + suffix, "09200000" + suffix.Length);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), tenantId, "S-PLAN-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-PLAN-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

        return (farmer.Id, order.Id);
    }
}
