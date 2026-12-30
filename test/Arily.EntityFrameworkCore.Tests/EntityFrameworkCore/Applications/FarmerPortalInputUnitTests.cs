using System;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P1-07b: trang phiếu của nông dân hiển thị theo đơn vị thương lái đã nhập (tích hợp, qua portal service).</summary>
public class FarmerPortalInputUnitTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234567";
    private const string Ip = "198.51.100.1";

    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IFarmerPortalAppService _portal;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly ICurrentTenant _currentTenant;

    public FarmerPortalInputUnitTests()
    {
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Ticket_Entered_In_Ta_Is_Shown_As_Ta_With_Kg_On_Portal_Page()
    {
        var (tenantId, secret, ticketId) = await SetupAsync("TA", WeightUnit.Ta, gross: 13m, tare: 0.5m);

        using (_currentTenant.Change(tenantId))
        {
            var result = await WithUnitOfWorkAsync(() => _portal.GetTicketAsync(secret, ticketId, Ip, "test"));
            result.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            result.Ticket.ShouldNotBeNull();
            result.Ticket!.InputUnit.ShouldBe(WeightUnit.Ta);
            result.Ticket.NetWeightKg.ShouldBe(1250m);

            var html = FarmerPortalHtmlRenderer.RenderTicket(result.Ticket, secret);
            html.ShouldContain("tạ");
            html.ShouldContain("kg");
            html.ShouldContain("12,5 tạ (1.250 kg)");
        }
    }

    [Fact]
    public async Task Ticket_Entered_In_Kg_Is_Shown_In_Kg_Only_On_Portal_Page()
    {
        var (tenantId, secret, ticketId) = await SetupAsync("KG", WeightUnit.Kg, gross: 1300m, tare: 50m);

        using (_currentTenant.Change(tenantId))
        {
            var result = await WithUnitOfWorkAsync(() => _portal.GetTicketAsync(secret, ticketId, Ip, "test"));
            result.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            result.Ticket!.InputUnit.ShouldBe(WeightUnit.Kg);

            var html = FarmerPortalHtmlRenderer.RenderTicket(result.Ticket, secret);
            html.ShouldContain("1.250 kg");
            html.ShouldNotContain("tạ");
        }
    }

    private async Task<(Guid TenantId, string Secret, Guid TicketId)> SetupAsync(
        string suffix, WeightUnit unit, decimal gross, decimal tare)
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

            var farmer = new Farmer(Guid.NewGuid(), tenantId, "F-IU-" + suffix, "Nong dan " + suffix, Phone);
            await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
            await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.DebtView,
                Channel = ConsentChannel.WebLink,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });

            var session = new CollectionSession(Guid.NewGuid(), tenantId, "S-IU-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
            {
                Status = CollectionSessionStatus.Open
            };
            await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

            var order = await WithUnitOfWorkAsync(() => _orderAppService.CreateAsync(new CreatePurchaseOrderDto
            {
                SessionId = session.Id,
                FarmerId = farmer.Id,
                ProductId = Guid.NewGuid(),
                OrderNo = "PO-IU-" + suffix,
                PurchaseDate = DateTime.UtcNow,
                ExpectedQuantityKg = 1250,
                UnitPrice = 12_500
            }));
            var ticket = await WithUnitOfWorkAsync(() => _ticketAppService.CreateAsync(new CreateWeighingTicketDto
            {
                PurchaseOrderId = order.Id,
                TicketNo = "WT-IU-" + suffix,
                InputUnit = unit,
                GrossWeightKg = gross,
                TareWeightKg = tare,
                WeighedAt = DateTime.UtcNow,
                ConfirmOverThreshold = true
            }));

            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmer.Id, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
            return (tenantId, secret, ticket.Id);
        }
    }
}
