using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Notifications;
using Arily.PriceBoard;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P1-05b: báo giá cho nông dân qua hàng đợi thông báo khi thương lái đăng giá.</summary>
public class NotificationPriceAlertTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ICurrentTenant _currentTenant;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly PriceBoardManager _manager;

    public NotificationPriceAlertTests()
    {
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _orderRepository = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _settingRepository = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        _outboxRepository = GetRequiredService<IRepository<NotificationOutbox, Guid>>();
        _executer = GetRequiredService<IAsyncQueryableExecuter>();
        _manager = GetRequiredService<PriceBoardManager>();
    }

    [Fact]
    public async Task Publish_Enqueues_Only_For_Farmer_With_Order_And_Consent()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupSettingAsync(priceAlertEnabled: true);
            await CreatePolicyAsync();
            var productId = await CreateProductAsync();
            var withConsent = await CreateFarmerAsync(productId, hasOrder: true, consent: true);
            await CreateFarmerAsync(productId, hasOrder: true, consent: false);
            await CreateFarmerAsync(productId, hasOrder: false, consent: true);

            await PublishAsync(productId, 45_500);

            var all = await GetOutboxesAsync();
            all.Count.ShouldBe(1);
            all[0].FarmerId.ShouldBe(withConsent);
            all[0].SubjectType.ShouldBe(NotificationOutbox.SubjectPriceAlert);
            all[0].TemplateCode.ShouldBe(NotificationOutbox.TemplatePriceAlertV1);
            all[0].Channel.ShouldBe(NotificationChannel.ZaloZns);
            var today = _manager.TodayVn();
            all[0].IdempotencyKey.ShouldBe(NotificationOutboxEnqueuer.BuildPriceAlertIdempotencyKey(productId, today, withConsent));
            all[0].PayloadJson.ShouldContain("45.500");
        }
    }

    [Fact]
    public async Task Second_Publish_Same_Day_Sends_Nothing_More()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupSettingAsync(priceAlertEnabled: true);
            await CreatePolicyAsync();
            var productId = await CreateProductAsync();
            await CreateFarmerAsync(productId, hasOrder: true, consent: true);

            await PublishAsync(productId, 45_500);
            await PublishAsync(productId, 46_000); // sửa giá: SupersedesId != null
            await PublishAsync(productId, 47_000, grade: "A"); // khoá khác nhưng cùng khoá idempotency của ngày

            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Disabled_Setting_Sends_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupSettingAsync(priceAlertEnabled: false);
            await CreatePolicyAsync();
            var productId = await CreateProductAsync();
            await CreateFarmerAsync(productId, hasOrder: true, consent: true);

            await PublishAsync(productId, 45_500);

            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Inactive_Farmer_Gets_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupSettingAsync(priceAlertEnabled: true);
            await CreatePolicyAsync();
            var productId = await CreateProductAsync();
            await CreateFarmerAsync(productId, hasOrder: true, consent: true, status: FarmerStatus.Inactive);

            await PublishAsync(productId, 45_500);

            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Without_Template_Creates_No_Outbox_And_Returns_NoChannel()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupSettingAsync(priceAlertEnabled: true, template: null);
            await CreatePolicyAsync();
            var productId = await CreateProductAsync();
            var farmerId = await CreateFarmerAsync(productId, hasOrder: true, consent: true);

            var status = await WithUnitOfWorkAsync(async () =>
            {
                var enqueuer = GetRequiredService<NotificationOutboxEnqueuer>();
                var setting = (await enqueuer.GetSettingAsync())!;
                var farmer = await _farmerRepository.GetAsync(farmerId);
                var model = new PriceAlertMessageModel("Thuong lai", "Sau rieng", "", 45_500m, _manager.TodayVn());
                return await enqueuer.EnqueuePriceAlertAsync(setting, farmer, productId, _manager.TodayVn(), model);
            });
            status.ShouldBe(PriceAlertEnqueueStatus.NoChannel);

            await PublishAsync(productId, 45_500);

            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Max_Farmers_Per_Publish_Is_Respected()
    {
        var options = GetRequiredService<IOptions<PriceAlertOptions>>().Value;
        var old = options.MaxFarmersPerPublish;
        options.MaxFarmersPerPublish = 2;
        try
        {
            using (_currentTenant.Change(Guid.NewGuid()))
            {
                await SetupSettingAsync(priceAlertEnabled: true);
                await CreatePolicyAsync();
                var productId = await CreateProductAsync();
                for (var i = 0; i < 3; i++)
                    await CreateFarmerAsync(productId, hasOrder: true, consent: true);

                await PublishAsync(productId, 45_500);

                (await GetOutboxesAsync()).Count.ShouldBe(2);
            }
        }
        finally
        {
            options.MaxFarmersPerPublish = old;
        }
    }

    [Fact]
    public async Task Handler_Failure_Does_Not_Throw()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var uow = Substitute.For<IUnitOfWorkManager>();
            uow.Begin(Arg.Any<AbpUnitOfWorkOptions>(), Arg.Any<bool>())
                .Returns(_ => throw new InvalidOperationException("boom"));
            var handler = new PriceAlertEventHandler(
                uow,
                _currentTenant,
                GetRequiredService<NotificationOutboxEnqueuer>(),
                _orderRepository,
                _farmerRepository,
                _productRepository,
                _executer,
                GetRequiredService<IOptions<PriceAlertOptions>>(),
                GetRequiredService<IClock>(),
                NullLogger<PriceAlertEventHandler>.Instance);

            await Should.NotThrowAsync(() => handler.HandleEventAsync(new PriceBoardPublishedEto
            {
                TenantId = _currentTenant.Id,
                ProductId = Guid.NewGuid(),
                EntryId = Guid.NewGuid(),
                EffectiveDate = _manager.TodayVn(),
                UnitPricePerKg = 45_500m
            }));
        }
    }

    [Fact]
    public void Sms_Is_Unaccented_Within_160_And_Uses_Vi_Price_Format()
    {
        var model = new PriceAlertMessageModel("Thương lái Đạt", "Sầu riêng Ri6", "Loại 1", 45_500m, new DateOnly(2026, 12, 29));

        var sms = TemplateRenderer.RenderPriceAlertSms(model);

        sms.ShouldContain("45.500 d/kg");
        sms.Any(c => c > 127).ShouldBeFalse();
        sms.Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.SmsMaxLength);

        var longModel = model with { TraderDisplayName = new string('Đ', 200), ProductName = new string('ê', 200) };
        var longSms = TemplateRenderer.RenderPriceAlertSms(longModel);
        longSms.Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.SmsMaxLength);
        longSms.Any(c => c > 127).ShouldBeFalse();

        var zns = TemplateRenderer.BuildPriceAlertZnsParams(model);
        zns["price"].ShouldBe("45.500 đ/kg");
        zns["effective_date"].ShouldBe("29/12/2026");
        TemplateRenderer.BuildPriceAlertZnsParams(model with { Grade = "" }).ContainsKey("grade").ShouldBeFalse();
    }

    // ---------- Helpers ----------

    private Task PublishAsync(Guid productId, decimal price, string? grade = null)
        => WithUnitOfWorkAsync(() => _manager.PublishAsync(productId, grade, price, null, null, Guid.NewGuid(), true));

    private Task<List<NotificationOutbox>> GetOutboxesAsync() => WithUnitOfWorkAsync(async () =>
    {
        var q = await _outboxRepository.GetQueryableAsync();
        return await _executer.ToListAsync(q.OrderBy(x => x.CreationTime));
    });

    private async Task SetupSettingAsync(bool priceAlertEnabled, string? template = "tpl-price")
    {
        var tenantId = _currentTenant.Id;
        await WithUnitOfWorkAsync(async () =>
        {
            var setting = new TenantNotificationSetting(Guid.NewGuid(), tenantId);
            setting.Update("ZaloZns,PrintOnly", "oa-1", "tpl-ticket", 12, true, null, null, priceAlertEnabled, template);
            setting.SetZnsAccessTokenEncrypted(
                GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>().Encrypt("tok")!);
            await _settingRepository.InsertAsync(setting);
        });
    }

    private async Task CreatePolicyAsync()
    {
        var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
        {
            Title = "Chinh sach v1",
            ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
        });
        await _policyAppService.ActivateAsync(policy.Id);
    }

    private async Task<Guid> CreateProductAsync()
    {
        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(),
            "PA-" + Guid.NewGuid().ToString("N")[..6], "Sau rieng");
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));
        return product.Id;
    }

    private async Task<Guid> CreateFarmerAsync(
        Guid productId, bool hasOrder, bool consent, FarmerStatus status = FarmerStatus.Active)
    {
        var phone = "09" + Math.Abs(Guid.NewGuid().GetHashCode() % 100000000).ToString("D8");
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-" + Guid.NewGuid().ToString("N")[..6], "Nong dan", phone)
        {
            Status = status
        };
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        if (hasOrder)
        {
            var order = new PurchaseOrder(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), farmer.Id, productId,
                "PO-" + Guid.NewGuid().ToString("N")[..8], DateTime.UtcNow.AddDays(-5));
            await WithUnitOfWorkAsync(() => _orderRepository.InsertAsync(order));
        }

        if (consent)
        {
            await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.PriceAlert,
                Channel = ConsentChannel.ZaloZns,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });
        }

        return farmer.Id;
    }
}
