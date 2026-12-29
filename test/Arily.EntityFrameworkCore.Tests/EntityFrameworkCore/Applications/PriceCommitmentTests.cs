using System;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Collection.PriceCommitments;
using Arily.Collection.PurchaseOrders;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.PriceBoard;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class PriceCommitmentTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234567";

    private readonly IPriceCommitmentAppService _appService;
    private readonly IFarmerPortalAppService _portal;
    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly ICurrentTenant _currentTenant;

    public PriceCommitmentTests()
    {
        _appService = GetRequiredService<IPriceCommitmentAppService>();
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _gardenRepository = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private record Setup(Guid TenantId, Guid FarmerId, Guid ProductId, Guid SessionId, string Secret);

    [Fact]
    public async Task Lifecycle_Create_Send_Farmer_Confirms_And_Cannot_Edit()
    {
        var s = await SetupAsync("LC");
        using (_currentTenant.Change(s.TenantId))
        {
            var created = await CreateAsync(s);
            created.Status.ShouldBe(PriceCommitmentStatus.Draft);
            created.No.ShouldNotBeNullOrWhiteSpace();

            var sent = await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));
            sent.Status.ShouldBe(PriceCommitmentStatus.Sent);
            sent.TraderConfirmedAt.ShouldNotBeNull();

            var view = await WithUnitOfWorkAsync(() => _portal.ViewAsync(s.Secret, null, "198.51.100.1", "test"));
            view.Model!.PriceCommitments.ShouldContain(x => x.Id == created.Id);

            var confirm = await ConfirmAsync(s.Secret, created.Id);
            confirm.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            confirm.Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            var after = await WithUnitOfWorkAsync(() => _appService.GetAsync(created.Id));
            after.Status.ShouldBe(PriceCommitmentStatus.Confirmed);
            after.ConfirmedAt.ShouldNotBeNull();

            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
                _appService.UpdateAsync(created.Id, new UpdatePriceCommitmentDto
                {
                    PricePerKg = 20_000,
                    HarvestFrom = created.HarvestFrom,
                    HarvestTo = created.HarvestTo
                })));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentNotDraft);
        }
    }

    [Fact]
    public async Task Confirm_Twice_Returns_Same_Result_Without_Error()
    {
        var s = await SetupAsync("IDEM");
        Guid id;
        using (_currentTenant.Change(s.TenantId))
        {
            var created = await CreateAsync(s);
            await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));
            id = created.Id;
        }

        var first = await ConfirmAsync(s.Secret, id);
        var second = await ConfirmAsync(s.Secret, id);

        first.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        second.Status.ShouldBe(FarmerLinkAccessResult.Ok);
        second.Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        second.AlreadyExisted.ShouldBeTrue();
    }

    [Fact]
    public async Task Other_Farmer_Commitment_Is_NotFound_For_Confirm_And_Reject()
    {
        var a = await SetupAsync("OA");
        Guid otherId;
        using (_currentTenant.Change(a.TenantId))
        {
            var other = await CreateFarmerAsync("OB");
            var created = await CreateAsync(a with { FarmerId = other });
            await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));
            otherId = created.Id;
        }

        (await ConfirmAsync(a.Secret, otherId)).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await WithUnitOfWorkAsync(() => _portal.RejectPriceCommitmentAsync(a.Secret, otherId, "x", "198.51.100.1", "test")))
            .Status.ShouldBe(FarmerLinkAccessResult.NotFound);
        (await ConfirmAsync(a.Secret, Guid.NewGuid())).Status.ShouldBe(FarmerLinkAccessResult.NotFound);
    }

    [Fact]
    public async Task Farmer_Can_Reject_And_Reason_Is_Truncated()
    {
        var s = await SetupAsync("RJ");
        using (_currentTenant.Change(s.TenantId))
        {
            var created = await CreateAsync(s);
            await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));

            var result = await WithUnitOfWorkAsync(() => _portal.RejectPriceCommitmentAsync(
                s.Secret, created.Id, new string('a', 300), "198.51.100.1", "test"));
            result.Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            var after = await WithUnitOfWorkAsync(() => _appService.GetAsync(created.Id));
            after.Status.ShouldBe(PriceCommitmentStatus.Rejected);
            after.RejectReason!.Length.ShouldBe(200);
        }
    }

    [Fact]
    public async Task Garden_Of_Other_Farmer_Is_Rejected()
    {
        var s = await SetupAsync("GD");
        using (_currentTenant.Change(s.TenantId))
        {
            var other = await CreateFarmerAsync("GD2");
            var garden = new FarmerGarden(Guid.NewGuid(), s.TenantId, other, Guid.NewGuid(), "Vuon khac");
            await WithUnitOfWorkAsync(() => _gardenRepository.InsertAsync(garden));

            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
                _appService.CreateAsync(NewInput(s, gardenId: garden.Id))));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentGardenMismatch);
        }
    }

    [Fact]
    public async Task Overdue_Not_Confirmed_Is_Effectively_Expired()
    {
        var s = await SetupAsync("EX");
        using (_currentTenant.Change(s.TenantId))
        {
            var today = PriceBoardManager.ToVnDate(DateTime.UtcNow);
            var input = NewInput(s);
            input.HarvestFrom = today.AddDays(-10);
            input.HarvestTo = today.AddDays(-1);
            var created = await WithUnitOfWorkAsync(() => _appService.CreateAsync(input));
            created.Status.ShouldBe(PriceCommitmentStatus.Draft);
            created.EffectiveStatus.ShouldBe(PriceCommitmentStatus.Expired);
        }
    }

    [Fact]
    public async Task Order_Below_Confirmed_Commitment_Is_Flagged_Only_In_Range_And_Below_Price()
    {
        var s = await SetupAsync("FL");
        using (_currentTenant.Change(s.TenantId))
        {
            var created = await CreateAsync(s); // 12.000 đ/kg, từ hôm qua đến +5 ngày (giờ VN)

            // Chưa Confirmed: không cờ.
            (await CreateOrderAsync(s, "N0", 1_000)).BelowCommittedPrice.ShouldBeFalse();

            await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));
            (await CreateOrderAsync(s, "N1", 1_000)).BelowCommittedPrice.ShouldBeFalse(); // mới Sent
        }

        await ConfirmAsync(s.Secret, await FirstCommitmentIdAsync(s));

        using (_currentTenant.Change(s.TenantId))
        {
            var below = await CreateOrderAsync(s, "B", 11_999);
            below.BelowCommittedPrice.ShouldBeTrue();
            below.PriceCommitmentId.ShouldNotBeNull();

            var equal = await CreateOrderAsync(s, "E", 12_000);
            equal.BelowCommittedPrice.ShouldBeFalse();
            equal.PriceCommitmentId.ShouldBeNull();

            (await CreateOrderAsync(s, "H", 15_000)).BelowCommittedPrice.ShouldBeFalse();

            // Ngày đơn nằm ngoài khoảng thu hoạch.
            var late = await CreateOrderAsync(s, "L", 1_000, DateTime.UtcNow.AddDays(30));
            late.BelowCommittedPrice.ShouldBeFalse();

            // Sản phẩm khác.
            var otherProduct = await CreateProductAsync("OTHER");
            (await CreateOrderAsync(s with { ProductId = otherProduct }, "P", 1_000)).BelowCommittedPrice.ShouldBeFalse();
        }
    }

    // ---------- Helpers ----------

    private async Task<Guid> FirstCommitmentIdAsync(Setup s)
    {
        using (_currentTenant.Change(s.TenantId))
        {
            var list = await WithUnitOfWorkAsync(() => _appService.GetListAsync(new GetPriceCommitmentListInput
            {
                FarmerId = s.FarmerId,
                MaxResultCount = 10
            }));
            return list.Items[0].Id;
        }
    }

    private Task<FarmerPortalActionResult> ConfirmAsync(string token, Guid id)
        => WithUnitOfWorkAsync(() => _portal.ConfirmPriceCommitmentAsync(token, id, "198.51.100.1", "test"));

    private CreatePriceCommitmentDto NewInput(Setup s, Guid? gardenId = null)
    {
        var today = PriceBoardManager.ToVnDate(DateTime.UtcNow);
        return new CreatePriceCommitmentDto
        {
            FarmerId = s.FarmerId,
            ProductId = s.ProductId,
            GardenId = gardenId,
            PricePerKg = 12_000,
            EstimatedKg = 500,
            HarvestFrom = today.AddDays(-1),
            HarvestTo = today.AddDays(5)
        };
    }

    private Task<PriceCommitmentDto> CreateAsync(Setup s)
        => WithUnitOfWorkAsync(() => _appService.CreateAsync(NewInput(s)));

    private Task<PurchaseOrderDto> CreateOrderAsync(Setup s, string suffix, decimal unitPrice, DateTime? date = null)
        => WithUnitOfWorkAsync(() => _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = s.SessionId,
            FarmerId = s.FarmerId,
            ProductId = s.ProductId,
            OrderNo = "PO-PC-" + suffix,
            PurchaseDate = date ?? DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = unitPrice
        }));

    private async Task<Guid> CreateFarmerAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-PC-" + suffix, "Nong dan " + suffix, Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    private async Task<Guid> CreateProductAsync(string code)
    {
        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "PC-" + code, "San pham " + code);
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));
        return product.Id;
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

            var productId = await CreateProductAsync(suffix);
            var session = new CollectionSession(Guid.NewGuid(), tenantId, "S-PC-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
            {
                Status = CollectionSessionStatus.Open
            };
            await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmerId, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
            return new Setup(tenantId, farmerId, productId, session.Id, secret);
        }
    }
}
