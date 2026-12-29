using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Enums;
using Arily.Scales;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class ScaleTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IScaleAppService _scaleAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly ICurrentTenant _currentTenant;

    public ScaleTests()
    {
        _scaleAppService = GetRequiredService<IScaleAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private static DateOnly TodayVn => Scale.ToVietnamDate(DateTime.UtcNow);

    private static CreateScaleDto NewScale(string code, decimal capacity = 500, DateOnly? expiresAt = null) => new()
    {
        Code = code,
        Name = "Can " + code,
        SerialNumber = "SN-" + code,
        MaxCapacityKg = capacity,
        DivisionKg = 0.1m,
        VerificationCertificateNo = "KD-" + code,
        VerifiedAt = TodayVn.AddDays(-300),
        VerificationExpiresAt = expiresAt ?? TodayVn.AddDays(65)
    };

    [Fact]
    public async Task Create_And_Get_Scale()
    {
        var created = await _scaleAppService.CreateAsync(NewScale("SC-CREATE"));

        var loaded = await _scaleAppService.GetAsync(created.Id);
        loaded.Code.ShouldBe("SC-CREATE");
        loaded.IsActive.ShouldBeTrue();
        loaded.MaxCapacityKg.ShouldBe(500);
        loaded.VerificationStatus.ShouldBe(ScaleVerificationStatus.Valid);
    }

    [Fact]
    public async Task Duplicate_Code_In_Same_Tenant_Should_Throw_But_Other_Tenant_Is_Ok()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        using (_currentTenant.Change(tenantA))
        {
            await _scaleAppService.CreateAsync(NewScale("SC-DUP"));
            var ex = await Should.ThrowAsync<BusinessException>(() => _scaleAppService.CreateAsync(NewScale("SC-DUP")));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.ScaleCodeAlreadyExists);
        }

        using (_currentTenant.Change(tenantB))
        {
            var other = await _scaleAppService.CreateAsync(NewScale("SC-DUP"));
            other.Code.ShouldBe("SC-DUP");
        }
    }

    [Fact]
    public async Task Tenant_B_Should_Not_See_Scale_Of_Tenant_A()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid scaleA;

        using (_currentTenant.Change(tenantA))
        {
            scaleA = (await _scaleAppService.CreateAsync(NewScale("SC-ISO"))).Id;
            (await _scaleAppService.GetListAsync(new GetScaleListInput { MaxResultCount = 50 })).TotalCount.ShouldBe(1);
        }

        using (_currentTenant.Change(tenantB))
        {
            (await _scaleAppService.GetListAsync(new GetScaleListInput { MaxResultCount = 50 })).TotalCount.ShouldBe(0);
            await Should.ThrowAsync<EntityNotFoundException>(() => _scaleAppService.GetAsync(scaleA));
        }
    }

    [Fact]
    public async Task Ticket_With_Scale_From_Other_Tenant_Should_Throw_ScaleNotFound()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid scaleA;

        using (_currentTenant.Change(tenantA))
            scaleA = (await _scaleAppService.CreateAsync(NewScale("SC-XT"))).Id;

        using (_currentTenant.Change(tenantB))
        {
            var orderId = await CreateOrderAsync("XT");
            var input = NewTicket(orderId, "WT-XT", 100, scaleA);
            var ex = await Should.ThrowAsync<BusinessException>(() => _ticketAppService.CreateAsync(input));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.ScaleNotFound);
        }
    }

    [Fact]
    public async Task List_Filters_By_IsActive_And_Pages()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            await _scaleAppService.CreateAsync(NewScale("SC-L1"));
            var l2 = await _scaleAppService.CreateAsync(NewScale("SC-L2"));
            await _scaleAppService.CreateAsync(NewScale("SC-L3"));
            await _scaleAppService.DeactivateAsync(l2.Id);

            var active = await _scaleAppService.GetListAsync(new GetScaleListInput { IsActive = true, MaxResultCount = 50 });
            active.TotalCount.ShouldBe(2);
            active.Items.Select(x => x.Code).ShouldBe(new[] { "SC-L1", "SC-L3" });

            var inactive = await _scaleAppService.GetListAsync(new GetScaleListInput { IsActive = false, MaxResultCount = 50 });
            inactive.TotalCount.ShouldBe(1);

            var page = await _scaleAppService.GetListAsync(new GetScaleListInput { SkipCount = 1, MaxResultCount = 1 });
            page.TotalCount.ShouldBe(3);
            page.Items.Single().Code.ShouldBe("SC-L2");
        }
    }

    [Fact]
    public async Task Ticket_Over_Capacity_Should_Throw_And_Create_Nothing()
    {
        var scale = await _scaleAppService.CreateAsync(NewScale("SC-CAP", capacity: 50));
        var orderId = await CreateOrderAsync("CAP");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ticketAppService.CreateAsync(NewTicket(orderId, "WT-CAP", 100, scale.Id)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ScaleOverCapacity);

        (await _ticketAppService.GetListAsync(orderId)).Items.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Ticket_With_Inactive_Scale_Should_Throw()
    {
        var scale = await _scaleAppService.CreateAsync(NewScale("SC-OFF"));
        await _scaleAppService.DeactivateAsync(scale.Id);
        var orderId = await CreateOrderAsync("OFF");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ticketAppService.CreateAsync(NewTicket(orderId, "WT-OFF", 100, scale.Id)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ScaleInactive);
    }

    [Fact]
    public async Task Ticket_With_Unknown_Scale_Should_Throw_NotFound()
    {
        var orderId = await CreateOrderAsync("NF");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ticketAppService.CreateAsync(NewTicket(orderId, "WT-NF", 100, Guid.NewGuid())));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ScaleNotFound);
    }

    [Fact]
    public async Task Ticket_With_Expired_Scale_Should_Be_Created_With_Warning_Flag()
    {
        var scale = await _scaleAppService.CreateAsync(NewScale("SC-EXP", expiresAt: TodayVn.AddDays(-1)));
        var orderId = await CreateOrderAsync("EXP");

        var ticket = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-EXP", 100, scale.Id));

        ticket.ScaleVerificationExpired.ShouldBeTrue();
        ticket.ScaleId.ShouldBe(scale.Id);
        ticket.ScaleCode.ShouldBe("SC-EXP");
        (await _ticketAppService.GetAsync(ticket.Id)).ScaleVerificationExpired.ShouldBeTrue();
    }

    [Fact]
    public async Task Ticket_With_Valid_Scale_Should_Not_Raise_Flag()
    {
        var scale = await _scaleAppService.CreateAsync(NewScale("SC-OK", expiresAt: TodayVn.AddDays(200)));
        var orderId = await CreateOrderAsync("OK");

        var ticket = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-OK", 100, scale.Id));

        ticket.ScaleVerificationExpired.ShouldBeFalse();
        ticket.ScaleVerificationExpiresAt.ShouldBe(TodayVn.AddDays(200));
    }

    [Fact]
    public async Task Ticket_Without_Scale_Should_Still_Be_Created()
    {
        var orderId = await CreateOrderAsync("NOSCALE");

        var ticket = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-NOSCALE", 100, null));

        ticket.ScaleId.ShouldBeNull();
        ticket.ScaleCode.ShouldBeNull();
        ticket.ScaleVerificationExpiresAt.ShouldBeNull();
        ticket.ScaleVerificationExpired.ShouldBeFalse();
    }

    [Fact]
    public async Task Editing_Scale_Should_Not_Change_Existing_Ticket_Snapshot()
    {
        var originalExpiry = TodayVn.AddDays(20);
        var scale = await _scaleAppService.CreateAsync(NewScale("SC-SNAP", expiresAt: originalExpiry));
        var orderId = await CreateOrderAsync("SNAP");
        var ticket = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-SNAP", 100, scale.Id));

        await _scaleAppService.UpdateAsync(scale.Id, new UpdateScaleDto
        {
            Name = "Can da kiem dinh lai",
            MaxCapacityKg = 1000,
            VerificationCertificateNo = "KD-NEW",
            VerifiedAt = TodayVn,
            VerificationExpiresAt = TodayVn.AddDays(365)
        });
        await _scaleAppService.DeactivateAsync(scale.Id);

        var reloaded = await _ticketAppService.GetAsync(ticket.Id);
        reloaded.ScaleId.ShouldBe(scale.Id);
        reloaded.ScaleCode.ShouldBe("SC-SNAP");
        reloaded.ScaleVerificationExpiresAt.ShouldBe(originalExpiry);
        reloaded.ScaleVerificationExpired.ShouldBeFalse();
    }

    private static CreateWeighingTicketDto NewTicket(Guid orderId, string ticketNo, decimal gross, Guid? scaleId) => new()
    {
        PurchaseOrderId = orderId,
        TicketNo = ticketNo,
        GrossWeightKg = gross,
        TareWeightKg = 2,
        WeighedAt = DateTime.UtcNow,
        ScaleId = scaleId
    };

    private async Task<Guid> CreateOrderAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-SC-" + suffix, "Nong dan " + suffix, "09" + Random.Shared.Next(10_000_000, 99_999_999));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), _currentTenant.Id, "S-SC-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-SC-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });
        return order.Id;
    }
}
