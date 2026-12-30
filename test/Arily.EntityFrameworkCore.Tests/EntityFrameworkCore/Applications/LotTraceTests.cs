using System;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DistributedLocking;
using Arily.Catalog;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Inventory;
using Arily.Inventory.LotTrace;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P3-01: link truy xuất công khai /t/{token}, không lộ PII.</summary>
public class LotTraceTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0907654321";
    private const string FarmerName = "Tran Thi Hoa";
    private const string GardenName = "Vuon chi Hoa Dak Lak";
    private const string Boundary =
        "{\"type\":\"Polygon\",\"coordinates\":[[[108.0,12.0],[108.001,12.0],[108.001,12.001],[108.0,12.001],[108.0,12.0]]]}";

    private readonly ILotTraceAppService _admin;
    private readonly ILotTracePublicAppService _public;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<LotTraceLink, Guid> _linkRepository;
    private readonly ICurrentTenant _currentTenant;

    public LotTraceTests()
    {
        _admin = GetRequiredService<ILotTraceAppService>();
        _public = GetRequiredService<ILotTracePublicAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _gardenRepository = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _lotRepository = GetRequiredService<IRepository<Lot, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _linkRepository = GetRequiredService<IRepository<LotTraceLink, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Public_AppService_Disables_Auditing()
    {
        typeof(LotTracePublicAppService).GetCustomAttributes(typeof(DisableAuditingAttribute), inherit: true)
            .ShouldNotBeEmpty();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Create_Then_Read_With_Consent_Returns_Region_And_Area()
    {
        string token;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T1", withConsent: true);
            var created = await CreateAsync(lotId);
            created.Token.Length.ShouldBe(43);
            created.Url.ShouldEndWith("/" + created.Token);
            token = created.Token;

            // DB chỉ giữ hash.
            var link = await WithUnitOfWorkAsync(() => _linkRepository.GetAsync(created.LinkId));
            link.TokenHash.ShouldBe(FarmerAccessLinkManager.ComputeHash(token));
            link.TokenHash.ShouldNotContain(token);
        }

        // Người xem ẩn danh: không có tenant hiện tại.
        var dto = await ReadAsync(token);
        dto.ShouldNotBeNull();
        dto!.ProductName.ShouldBe("Ca phe nhan");
        dto.LotCode.ShouldBe("LOT-T1");
        dto.TraderName.ShouldStartWith("test-");
        dto.Region.ShouldNotBeNull();
        dto.Region!.ProvinceCode.ShouldBe("66");
        dto.Region.DistrictCode.ShouldBe("643");
        dto.GardenAreaHectare.ShouldNotBeNull();
        dto.GardenAreaHectare!.Value.ShouldBeGreaterThan(0m);
        dto.GardenAreaHectare.Value.ShouldNotBe(2.5m); // diện tích đo, không phải kê khai
        dto.GardenAreaSource.ShouldBe("measured");
        dto.HasBoundary.ShouldBeTrue();
        // 20:00 UTC ngày 10 = 03:00 ngày 11 giờ Việt Nam.
        dto.ReceivedDate.ShouldBe(new DateOnly(2026, 12, 11));
    }

    [Fact]
    public async Task Consent_Granted_With_Any_Channel_Still_Shows_Region()
    {
        string token;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T10", withConsent: true, channel: ConsentChannel.Any);
            token = (await CreateAsync(lotId)).Token;
        }

        var dto = await ReadAsync(token);
        dto.ShouldNotBeNull();
        dto!.Region.ShouldNotBeNull();
        dto.Region!.ProvinceCode.ShouldBe("66");
        dto.GardenAreaHectare.ShouldNotBeNull();
    }

    [Fact]
    public async Task Garden_Without_Boundary_Returns_Declared_Area()
    {
        string token;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T11", withConsent: true, withBoundary: false);
            token = (await CreateAsync(lotId)).Token;
        }

        var dto = await ReadAsync(token);
        dto.ShouldNotBeNull();
        dto!.GardenAreaHectare.ShouldBe(2.5m);
        dto.GardenAreaSource.ShouldBe("declared");
        dto.HasBoundary.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_Consent_Region_And_Garden_Are_Null_But_Basics_Remain()
    {
        string token;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T2", withConsent: false);
            token = (await CreateAsync(lotId)).Token;
        }

        var dto = await ReadAsync(token);
        dto.ShouldNotBeNull();
        dto!.Region.ShouldBeNull();
        dto.GardenAreaHectare.ShouldBeNull();
        dto.GardenAreaSource.ShouldBeNull();
        dto.HasBoundary.ShouldBeFalse();
        dto.ProductName.ShouldBe("Ca phe nhan");
        dto.LotCode.ShouldBe("LOT-T2");
        dto.TraderName.ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Serialized_Dto_Has_No_Pii(bool withConsent)
    {
        string token;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T3" + withConsent, withConsent);
            token = (await CreateAsync(lotId)).Token;
        }

        var json = JsonSerializer.Serialize(await ReadAsync(token));
        json.ShouldNotContain(FarmerName);
        json.ShouldNotContain(Phone);
        json.ShouldNotContain(GardenName);
        json.ShouldNotContain("108.0");
        json.ShouldNotContain("12.0");
        json.ShouldNotContain("coordinates");
        json.ShouldNotContain(token);
    }

    [Fact]
    public async Task Wrong_Or_Malformed_Token_Returns_Null()
    {
        (await ReadAsync("short")).ShouldBeNull();
        (await ReadAsync(null)).ShouldBeNull();
        (await ReadAsync(FarmerAccessLinkManager.GenerateSecret())).ShouldBeNull();
    }

    [Fact]
    public async Task Revoke_Makes_Token_Return_Null()
    {
        string token;
        Guid lotId;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            lotId = await SetupLotAsync("T5", withConsent: true);
            token = (await CreateAsync(lotId)).Token;
            await WithUnitOfWorkAsync(() => _admin.RevokeAsync(lotId));

            // Thu hồi lần hai: không còn link Active.
            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _admin.RevokeAsync(lotId)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.LotTraceLinkNotFound);
        }

        (await ReadAsync(token)).ShouldBeNull();
    }

    [Fact]
    public async Task Creating_Again_Kills_The_Old_Link()
    {
        string oldToken, newToken;
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T6", withConsent: true);
            oldToken = (await CreateAsync(lotId)).Token;
            newToken = (await CreateAsync(lotId)).Token;
            newToken.ShouldNotBe(oldToken);
        }

        (await ReadAsync(oldToken)).ShouldBeNull();
        (await ReadAsync(newToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Other_Tenant_Cannot_Create_Link_For_Lot()
    {
        Guid lotId;
        using (_currentTenant.Change(Guid.NewGuid()))
            lotId = await SetupLotAsync("T7", withConsent: true);

        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => CreateAsync(lotId));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.LotTraceLotNotFound);
        }
    }

    [Fact]
    public async Task Deleted_Lot_Returns_Null()
    {
        string token;
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var lotId = await SetupLotAsync("T8", withConsent: true);
            token = (await CreateAsync(lotId)).Token;
            await WithUnitOfWorkAsync(() => _lotRepository.DeleteAsync(lotId));
        }

        (await ReadAsync(token)).ShouldBeNull();
    }

    [Fact]
    public async Task Inactive_Tenant_Returns_Null()
    {
        string token;
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var lotId = await SetupLotAsync("T9", withConsent: true);
            token = (await CreateAsync(lotId)).Token;
        }

        (await ReadAsync(token)).ShouldNotBeNull();
        var store = GetRequiredService<ITenantStore>() as FakeTenantStore;
        store.ShouldNotBeNull();
        store!.Deactivate(tenantId);
        try
        {
            (await ReadAsync(token)).ShouldBeNull();
        }
        finally
        {
            store.Reset();
        }
    }

    [Fact]
    public async Task Create_Maps_Unique_Violation_On_Insert_To_LotTraceLinkConflict()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T20", withConsent: false);
            var service = CreateServiceWithFailingInsert(new DbUpdateException(
                "save failed", new Exception("SQLite Error 19: 'UNIQUE constraint failed: AppLotTraceLinks.TenantId, AppLotTraceLinks.LotId'.")));

            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => service.CreateAsync(lotId)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.LotTraceLinkConflict);
        }
    }

    [Fact]
    public async Task Create_Does_Not_Map_Non_Unique_DbUpdateException()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T21", withConsent: false);
            var service = CreateServiceWithFailingInsert(new DbUpdateException(
                "save failed", new Exception("FOREIGN KEY constraint failed")));

            await Should.ThrowAsync<DbUpdateException>(() => WithUnitOfWorkAsync(() => service.CreateAsync(lotId)));
        }
    }

    [Fact]
    public async Task Create_Does_Not_Map_Unique_Message_Without_DbUpdateException()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var lotId = await SetupLotAsync("T22", withConsent: false);
            var service = CreateServiceWithFailingInsert(new InvalidOperationException("unique something"));

            await Should.ThrowAsync<InvalidOperationException>(() => WithUnitOfWorkAsync(() => service.CreateAsync(lotId)));
        }
    }

    [Theory]
    [InlineData("UX_LotTraceLinks_Tenant_Lot_Active", true)]
    [InlineData("duplicate key violates unique constraint (SQLSTATE 23505)", true)]
    [InlineData("23505", true)]
    [InlineData("timeout expired", false)]
    public void IsActiveLinkUniqueViolation_Detects_By_Message_Through_Inner_Exception(string message, bool expected)
    {
        var method = typeof(LotTraceAppService).GetMethod(
            "IsActiveLinkUniqueViolation", BindingFlags.NonPublic | BindingFlags.Static);
        method.ShouldNotBeNull();

        var ex = new DbUpdateException("save failed", new Exception("outer", new Exception(message)));
        ((bool)method!.Invoke(null, new object[] { ex })!).ShouldBe(expected);
    }

    /// <summary>Dựng service thật nhưng repository link ném lỗi khi Insert, mô phỏng request thua cuộc đua unique index.</summary>
    private LotTraceAppService CreateServiceWithFailingInsert(Exception insertError)
    {
        var proxy = DispatchProxy.Create<IRepository<LotTraceLink, Guid>, FailingInsertRepositoryProxy>();
        var p = (FailingInsertRepositoryProxy)(object)proxy;
        p.Target = _linkRepository;
        p.Error = insertError;

        return new LotTraceAppService(
            _lotRepository, proxy, GetRequiredService<IConfiguration>(), GetRequiredService<IAbpDistributedLock>())
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };
    }

    public class FailingInsertRepositoryProxy : DispatchProxy
    {
        public object Target { get; set; } = null!;
        public Exception Error { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == "InsertAsync")
                throw Error;
            try
            {
                return targetMethod.Invoke(Target, args);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
        }
    }

    private Task<CreateLotTraceLinkResult> CreateAsync(Guid lotId)
        => WithUnitOfWorkAsync(() => _admin.CreateAsync(lotId));

    private Task<PublicLotTraceDto?> ReadAsync(string? token)
        => WithUnitOfWorkAsync(() => _public.GetAsync(token));

    private async Task<Guid> SetupLotAsync(
        string suffix, bool withConsent, ConsentChannel channel = ConsentChannel.WebLink, bool withBoundary = true)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-" + suffix, FarmerName, Phone)
        {
            ProvinceCode = "66",
            DistrictCode = "643"
        };
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        if (withConsent)
        {
            var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
            {
                Title = "Chinh sach v1",
                ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
            });
            await _policyAppService.ActivateAsync(policy.Id);
            await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.Traceability,
                Channel = channel,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });
        }

        var garden = new FarmerGarden(Guid.NewGuid(), _currentTenant.Id, farmer.Id, Guid.NewGuid(), GardenName)
        {
            AreaHectare = 2.5m
        };
        if (withBoundary)
            garden.SetBoundary(Boundary);
        await WithUnitOfWorkAsync(() => _gardenRepository.InsertAsync(garden));

        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "SP-" + suffix, "Ca phe nhan");
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));

        var lot = new Lot(Guid.NewGuid(), _currentTenant.Id, "LOT-" + suffix, Guid.NewGuid(), farmer.Id, product.Id,
            Guid.NewGuid(), 100m, new DateTime(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc));
        lot.SetSource(Guid.NewGuid(), garden.Id);
        await WithUnitOfWorkAsync(() => _lotRepository.InsertAsync(lot));
        return lot.Id;
    }
}
