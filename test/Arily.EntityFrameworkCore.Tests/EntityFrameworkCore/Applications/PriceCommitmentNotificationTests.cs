using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Collection.PriceCommitments;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Notifications;
using Arily.PriceBoard;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P3-04b: báo Zalo cho nông dân khi gửi / huỷ giá hẹn.</summary>
public class PriceCommitmentNotificationTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0901234567";

    private readonly IPriceCommitmentAppService _appService;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly ICurrentTenant _currentTenant;

    public PriceCommitmentNotificationTests()
    {
        _appService = GetRequiredService<IPriceCommitmentAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _settingRepository = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        _outboxRepository = GetRequiredService<IRepository<NotificationOutbox, Guid>>();
        _executer = GetRequiredService<IAsyncQueryableExecuter>();
        _currentTenant = GetRequiredService<ICurrentTenant>();

        var config = GetRequiredService<IConfiguration>();
        config[NotificationTemplateConfig.SentKey] = "tpl-pc-sent";
        config[NotificationTemplateConfig.CancelledKey] = "tpl-pc-cancelled";
    }

    [Fact]
    public async Task Send_With_Consent_Enqueues_One_Outbox_And_Repeat_Does_Not_Duplicate()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, productId) = await SetupAsync(consent: true);
            var created = await CreateAsync(farmerId, productId);

            await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));

            var all = await GetOutboxesAsync();
            all.Count.ShouldBe(1);
            all[0].IdempotencyKey.ShouldBe($"pc-sent:{created.Id}");
            all[0].SubjectType.ShouldBe(NotificationOutbox.SubjectPriceCommitmentSent);
            all[0].TemplateCode.ShouldBe(NotificationOutbox.TemplatePriceCommitmentSentV1);
            all[0].Channel.ShouldBe(NotificationChannel.ZaloZns);
            all[0].SubjectId.ShouldBe(created.Id);
            all[0].PayloadJson.ShouldContain(created.No);
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(all[0].PayloadJson)!["price"]
                .ShouldBe("12.000 đ/kg");
            all[0].PayloadJson.ShouldNotContain(Phone);

            // Gửi lại lần 2 bị nghiệp vụ từ chối (không còn Draft) và không xếp thêm tin.
            await Should.ThrowAsync<Exception>(() => WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id)));
            (await GetOutboxesAsync()).Count.ShouldBe(1);

            // Gọi thẳng enqueuer lần nữa vẫn idempotent.
            var entity = await WithUnitOfWorkAsync(async () =>
                await GetRequiredService<IRepository<PriceCommitment, Guid>>().GetAsync(created.Id));
            var status = await WithUnitOfWorkAsync(() => GetRequiredService<NotificationOutboxEnqueuer>()
                .EnqueuePriceCommitmentSentAsync(entity, null));
            status.ShouldBe(PriceCommitmentEnqueueStatus.AlreadyEnqueued);
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Send_Without_Consent_Succeeds_And_Enqueues_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, productId) = await SetupAsync(consent: false);
            var created = await CreateAsync(farmerId, productId);

            var sent = await WithUnitOfWorkAsync(() => _appService.SendAsync(created.Id));

            sent.Status.ShouldBe(PriceCommitmentStatus.Sent);
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Cancel_Confirmed_Enqueues_Cancelled_With_Truncated_Reason_But_Draft_And_Sent_Do_Not()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, productId) = await SetupAsync(consent: true);

            var draft = await CreateAsync(farmerId, productId);
            await WithUnitOfWorkAsync(() => _appService.CancelAsync(draft.Id, new CancelPriceCommitmentDto { Reason = "x" }));
            (await GetOutboxesAsync()).Count.ShouldBe(0);

            var sentOnly = await CreateAsync(farmerId, productId);
            await WithUnitOfWorkAsync(() => _appService.SendAsync(sentOnly.Id));
            await WithUnitOfWorkAsync(() => _appService.CancelAsync(sentOnly.Id, new CancelPriceCommitmentDto { Reason = "y" }));
            (await GetOutboxesAsync()).Select(x => x.IdempotencyKey).ShouldBe(new[] { $"pc-sent:{sentOnly.Id}" });

            var confirmed = await CreateAsync(farmerId, productId);
            await WithUnitOfWorkAsync(() => _appService.SendAsync(confirmed.Id));
            await WithUnitOfWorkAsync(async () =>
            {
                var repo = GetRequiredService<IRepository<PriceCommitment, Guid>>();
                var e = await repo.GetAsync(confirmed.Id);
                e.Confirm(DateTime.UtcNow, PriceBoardManager.ToVnDate(DateTime.UtcNow), "ip-hash");
                await repo.UpdateAsync(e);
            });
            await WithUnitOfWorkAsync(() => _appService.CancelAsync(
                confirmed.Id, new CancelPriceCommitmentDto { Reason = new string('a', 150) }));

            var cancelled = (await GetOutboxesAsync()).Single(x => x.IdempotencyKey == $"pc-cancelled:{confirmed.Id}");
            cancelled.SubjectType.ShouldBe(NotificationOutbox.SubjectPriceCommitmentCancelled);
            cancelled.TemplateCode.ShouldBe(NotificationOutbox.TemplatePriceCommitmentCancelledV1);
            cancelled.PayloadJson.ShouldContain(confirmed.No);
            cancelled.PayloadJson.ShouldContain(new string('a', 100));
            cancelled.PayloadJson.ShouldNotContain(new string('a', 101));
            cancelled.PayloadJson.ShouldNotContain(Phone);
        }
    }

    [Fact]
    public async Task Cancel_Confirmed_Without_Consent_Succeeds_Without_Outbox()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, productId) = await SetupAsync(consent: false);
            var c = await CreateAsync(farmerId, productId);
            await WithUnitOfWorkAsync(() => _appService.SendAsync(c.Id));
            await WithUnitOfWorkAsync(async () =>
            {
                var repo = GetRequiredService<IRepository<PriceCommitment, Guid>>();
                var e = await repo.GetAsync(c.Id);
                e.Confirm(DateTime.UtcNow, PriceBoardManager.ToVnDate(DateTime.UtcNow), "ip-hash");
                await repo.UpdateAsync(e);
            });

            var res = await WithUnitOfWorkAsync(() => _appService.CancelAsync(c.Id, new CancelPriceCommitmentDto { Reason = "r" }));

            res.Status.ShouldBe(PriceCommitmentStatus.Cancelled);
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public void Template_Params_Format_Price_Dates_And_Optional_Link()
    {
        var withLink = TemplateRenderer.BuildPriceCommitmentSentZnsParams(new PriceCommitmentSentMessageModel(
            "PC-1", "Sau rieng", 52_000m, new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 20), "https://p.test/f/abc"));
        withLink["price"].ShouldBe("52.000 đ/kg");
        withLink["harvest_range"].ShouldBe("05/01/2027 - 20/01/2027");
        withLink["link"].ShouldBe("https://p.test/f/abc");

        var noLink = TemplateRenderer.BuildPriceCommitmentSentZnsParams(new PriceCommitmentSentMessageModel(
            "PC-1", "Sau rieng", 52_000m, new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 20), null));
        noLink.ContainsKey("link").ShouldBeFalse();
    }

    // ---------- Helpers ----------

    private Task<PriceCommitmentDto> CreateAsync(Guid farmerId, Guid productId)
    {
        var today = PriceBoardManager.ToVnDate(DateTime.UtcNow);
        return WithUnitOfWorkAsync(() => _appService.CreateAsync(new CreatePriceCommitmentDto
        {
            FarmerId = farmerId,
            ProductId = productId,
            PricePerKg = 12_000,
            EstimatedKg = 500,
            HarvestFrom = today.AddDays(-1),
            HarvestTo = today.AddDays(5)
        }));
    }

    private Task<List<NotificationOutbox>> GetOutboxesAsync() => WithUnitOfWorkAsync(async () =>
    {
        var q = await _outboxRepository.GetQueryableAsync();
        return await _executer.ToListAsync(q.OrderBy(x => x.CreationTime));
    });

    private async Task<(Guid FarmerId, Guid ProductId)> SetupAsync(bool consent)
    {
        var tenantId = _currentTenant.Id;
        await WithUnitOfWorkAsync(async () =>
        {
            var setting = new TenantNotificationSetting(Guid.NewGuid(), tenantId);
            setting.Update("ZaloZns,PrintOnly", "oa-1", "tpl-ticket", 12, true);
            setting.SetZnsAccessTokenEncrypted(
                GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>().Encrypt("tok")!);
            await _settingRepository.InsertAsync(setting);
        });

        var farmer = new Farmer(Guid.NewGuid(), tenantId, "F-" + Guid.NewGuid().ToString("N")[..6], "Nong dan A", Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        var product = new Product(Guid.NewGuid(), tenantId, Guid.NewGuid(), Guid.NewGuid(),
            "PCN-" + Guid.NewGuid().ToString("N")[..6], "San pham A");
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));

        var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
        {
            Title = "Chinh sach v1",
            ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
        });
        await _policyAppService.ActivateAsync(policy.Id);

        // DebtView/WebLink cho việc cấp link; TicketNotification/ZaloZns cho kênh gửi.
        await GrantAsync(farmer.Id, ConsentPurpose.DebtView, ConsentChannel.WebLink);
        if (consent)
            await GrantAsync(farmer.Id, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns);

        return (farmer.Id, product.Id);
    }

    private Task GrantAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
        => _consentAppService.GrantAsync(farmerId, new GrantConsentInput
        {
            Purpose = purpose,
            Channel = channel,
            CollectedVia = ConsentCollectedVia.InApp,
            ClientRequestId = Guid.NewGuid()
        });
}
