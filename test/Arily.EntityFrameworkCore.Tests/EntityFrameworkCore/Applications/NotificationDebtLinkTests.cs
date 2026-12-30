using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P1-02b: gửi link công nợ qua hàng đợi thông báo.</summary>
public class NotificationDebtLinkTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0912345678";
    private const string Token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCde";
    private const string Url = "https://portal.example.test/f/" + Token;

    private sealed class FakeSender : INotificationSender
    {
        private readonly Queue<SendResult> _results;
        public string? LastParamsJson { get; private set; }
        public FakeSender(params SendResult[] results) => _results = new Queue<SendResult>(results);
        public NotificationChannel Channel => NotificationChannel.ZaloZns;
        public Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default) => Task.FromResult(true);

        public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default)
        {
            LastParamsJson = System.Text.Json.JsonSerializer.Serialize(message.Params);
            return Task.FromResult(_results.Count > 0 ? _results.Dequeue() : SendResult.Ok("m-1"));
        }
    }

    private sealed class FakeResolver : INotificationSenderResolver
    {
        private readonly INotificationSender _zns;
        public FakeResolver(INotificationSender zns) => _zns = zns;

        public INotificationSender? Resolve(NotificationChannel channel) => channel switch
        {
            NotificationChannel.ZaloZns => _zns,
            NotificationChannel.PrintOnly => new PrintOnlySender(),
            _ => null
        };
    }

    private readonly ICurrentTenant _currentTenant;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly IAsyncQueryableExecuter _executer;

    public NotificationDebtLinkTests()
    {
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _settingRepository = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        _outboxRepository = GetRequiredService<IRepository<NotificationOutbox, Guid>>();
        _executer = GetRequiredService<IAsyncQueryableExecuter>();
    }

    [Fact]
    public async Task Enqueue_With_Consents_Creates_One_Zns_Outbox_With_Debtlink_Key()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true);
            var linkId = Guid.NewGuid();

            var (status, outbox) = await EnqueueAsync(farmerId, linkId);

            status.ShouldBe(DebtLinkEnqueueStatus.Enqueued);
            outbox.ShouldNotBeNull();
            var all = await GetOutboxesAsync();
            all.Count.ShouldBe(1);
            all[0].IdempotencyKey.ShouldBe($"debtlink:{linkId}");
            all[0].Channel.ShouldBe(NotificationChannel.ZaloZns);
            all[0].SubjectType.ShouldBe(NotificationOutbox.SubjectDebtLink);
            all[0].TemplateCode.ShouldBe(NotificationOutbox.TemplateDebtLinkV1);
            all[0].SubjectId.ShouldBe(linkId);
        }
    }

    [Fact]
    public async Task Enqueue_Without_DebtView_Consent_Creates_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: false, channel: true);

            var (status, outbox) = await EnqueueAsync(farmerId, Guid.NewGuid());

            status.ShouldBe(DebtLinkEnqueueStatus.NoDebtViewConsent);
            outbox.ShouldBeNull();
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Enqueue_Without_Channel_Consent_Creates_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: false);

            var (status, outbox) = await EnqueueAsync(farmerId, Guid.NewGuid());

            status.ShouldBe(DebtLinkEnqueueStatus.NoChannelConsent);
            outbox.ShouldBeNull();
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Enqueue_Twice_For_Same_Link_Creates_One_Outbox()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true);
            var linkId = Guid.NewGuid();

            (await EnqueueAsync(farmerId, linkId)).Status.ShouldBe(DebtLinkEnqueueStatus.Enqueued);
            var second = await EnqueueAsync(farmerId, linkId);

            second.Status.ShouldBe(DebtLinkEnqueueStatus.AlreadyEnqueued);
            second.Outbox.ShouldBeNull();
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task After_Successful_Dispatch_Payload_No_Longer_Contains_Token()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true);
            var linkId = await InsertLinkAsync(farmerId, DateTime.UtcNow.AddDays(3));
            await EnqueueAsync(farmerId, linkId);
            (await GetOutboxesAsync())[0].PayloadJson.ShouldContain(Token);

            var sender = new FakeSender(SendResult.Ok("zalo-1"));
            var dispatcher = CreateDispatcher(sender);
            await WithUnitOfWorkAsync(() => dispatcher.ProcessDueAsync(DateTime.UtcNow.AddMinutes(1)));

            sender.LastParamsJson.ShouldNotBeNull();
            sender.LastParamsJson!.ShouldContain(Token); // sender vẫn nhận đủ link để gửi
            var after = (await GetOutboxesAsync()).Single();
            after.Status.ShouldBe(NotificationStatus.Sent);
            after.PayloadJson.ShouldNotContain(Token);
            after.PayloadJson.ShouldBe(NotificationOutbox.ScrubbedPayload);
        }
    }

    [Fact]
    public async Task Dispatch_Cancels_And_Scrubs_When_DebtView_Consent_Withdrawn()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true);
            await EnqueueAsync(farmerId, Guid.NewGuid());

            var consents = await _consentAppService.GetListAsync(farmerId);
            var debtView = consents.First(c => c.Purpose == ConsentPurpose.DebtView && c.IsEffective);
            await _consentAppService.RevokeAsync(farmerId, debtView.Id,
                new RevokeConsentInput { Via = ConsentCollectedVia.InApp });

            var sender = new FakeSender();
            await WithUnitOfWorkAsync(() => CreateDispatcher(sender).ProcessDueAsync(DateTime.UtcNow.AddMinutes(1)));

            var after = (await GetOutboxesAsync()).Single();
            after.Status.ShouldBe(NotificationStatus.Cancelled);
            after.PayloadJson.ShouldNotContain(Token);
            sender.LastParamsJson.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("missing")]
    public async Task Dispatch_Cancels_Without_Sending_When_Link_Is_No_Longer_Valid(string state)
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true);
            var linkId = state == "missing"
                ? Guid.NewGuid()
                : await InsertLinkAsync(farmerId, DateTime.UtcNow.AddDays(1), revoked: state == "revoked");
            await EnqueueAsync(farmerId, linkId);

            // "expired": thời điểm gửi đã qua hạn link.
            var now = state == "expired" ? DateTime.UtcNow.AddDays(2) : DateTime.UtcNow.AddMinutes(1);
            var sender = new FakeSender();
            await WithUnitOfWorkAsync(() => CreateDispatcher(sender).ProcessDueAsync(now));

            sender.LastParamsJson.ShouldBeNull();
            var after = (await GetOutboxesAsync()).Single();
            after.Status.ShouldBe(NotificationStatus.Cancelled);
            after.PayloadJson.ShouldNotContain(Token);
            after.LastError.ShouldNotBeNull();
            after.LastError!.ShouldStartWith("LINK_");
        }
    }

    [Fact]
    public async Task Without_DebtLink_Template_Falls_Back_To_PrintOnly()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true, debtLinkTemplate: null);

            var (status, outbox) = await EnqueueAsync(farmerId, Guid.NewGuid());

            status.ShouldBe(DebtLinkEnqueueStatus.Enqueued);
            outbox!.Channel.ShouldBe(NotificationChannel.PrintOnly);
        }
    }

    [Fact]
    public async Task Issue_With_SendToFarmer_And_Relative_Base_Url_Does_Not_Enqueue()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true, webLinkConsent: true);
            var appService = GetRequiredService<IFarmerAccessLinkAppService>();

            // Test host không cấu hình App:FarmerPortalUrl tuyệt đối → URL là "/f/<token>".
            var result = await WithUnitOfWorkAsync(() => appService.IssueAsync(farmerId,
                new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid(), SendToFarmer = true }));

            result.Url.ShouldNotBeNull();
            result.SendStatus.ShouldBe(DebtLinkEnqueueStatus.LinkBaseUrlNotConfigured);
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Issue_Without_SendToFarmer_Has_No_SendStatus()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(debtView: true, channel: true, webLinkConsent: true);
            var appService = GetRequiredService<IFarmerAccessLinkAppService>();

            var result = await WithUnitOfWorkAsync(() => appService.IssueAsync(farmerId,
                new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));

            result.SendStatus.ShouldBeNull();
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public void Template_Renders_Vietnam_Date_And_Unaccented_Sms()
    {
        // 18:00 UTC ngày 31/12 = 01:00 ngày 01/01 giờ Việt Nam.
        var model = new DebtLinkMessageModel("Đạt", Url, new DateTime(2026, 12, 31, 18, 0, 0, DateTimeKind.Utc));

        TemplateRenderer.FormatDate(model.ExpiresAt).ShouldBe("01/01/2027");
        TemplateRenderer.RenderDebtLinkText(model)
            .ShouldBe($"Thương lái Đạt gửi bác link xem công nợ: {Url}. Link hết hạn 01/01/2027.");

        var sms = TemplateRenderer.RenderDebtLinkSms(model);
        sms.ShouldContain("Link het han 01/01/2027.");
        sms.ShouldContain(Url);
        sms.Any(c => c > 127).ShouldBeFalse();
        sms.Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.SmsMaxLength);

        var zns = TemplateRenderer.BuildDebtLinkZnsParams(model);
        zns["expire_date"].ShouldBe("01/01/2027");
        zns["link"].ShouldBe(Url);
    }

    // ---------- Helpers ----------

    private Task<(DebtLinkEnqueueStatus Status, NotificationOutbox? Outbox)> EnqueueAsync(Guid farmerId, Guid linkId)
    {
        var enqueuer = GetRequiredService<NotificationOutboxEnqueuer>();
        return WithUnitOfWorkAsync(() => enqueuer.EnqueueDebtLinkAsync(
            farmerId, linkId, Url, new DateTime(2026, 12, 31, 18, 0, 0, DateTimeKind.Utc)));
    }

    private NotificationDispatcher CreateDispatcher(INotificationSender zns)
    {
        var resolver = new FakeResolver(zns);
        var enqueuer = ActivatorUtilities.CreateInstance<NotificationOutboxEnqueuer>(
            ServiceProvider, (INotificationSenderResolver)resolver);
        // Tắt giờ yên lặng để test không phụ thuộc giờ chạy.
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Notifications:QuietHours:Enabled"] = "false" })
            .Build();
        return ActivatorUtilities.CreateInstance<NotificationDispatcher>(
            ServiceProvider, enqueuer, (INotificationSenderResolver)resolver, config);
    }

    private Task<List<NotificationOutbox>> GetOutboxesAsync() => WithUnitOfWorkAsync(async () =>
    {
        var q = await _outboxRepository.GetQueryableAsync();
        return await _executer.ToListAsync(q.OrderBy(x => x.CreationTime));
    });

    private async Task<Guid> SetupAsync(
        bool debtView, bool channel, string? debtLinkTemplate = "tpl-debt", bool webLinkConsent = false)
    {
        var tenantId = _currentTenant.Id;

        await WithUnitOfWorkAsync(async () =>
        {
            var setting = new TenantNotificationSetting(Guid.NewGuid(), tenantId);
            setting.Update("ZaloZns,PrintOnly", "oa-1", "tpl-ticket", 12, true, debtLinkTemplate);
            setting.SetZnsAccessTokenEncrypted(
                GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>().Encrypt("tok")!);
            await _settingRepository.InsertAsync(setting);
        });

        var farmer = new Farmer(Guid.NewGuid(), tenantId, "F-" + Guid.NewGuid().ToString("N")[..6], "Nong dan A", Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var policy = await _policyAppService.CreateAsync(new CreatePrivacyPolicyVersionInput
        {
            Title = "Chinh sach v1",
            ContentText = "Noi dung chinh sach bao ve du lieu ca nhan"
        });
        await _policyAppService.ActivateAsync(policy.Id);

        if (debtView)
            await GrantAsync(farmer.Id, ConsentPurpose.DebtView, ConsentChannel.WebLink);
        if (channel)
            await GrantAsync(farmer.Id, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns);
        if (webLinkConsent && !debtView)
            await GrantAsync(farmer.Id, ConsentPurpose.DebtView, ConsentChannel.WebLink);

        return farmer.Id;
    }

    private async Task<Guid> InsertLinkAsync(Guid farmerId, DateTime expiresAt, bool revoked = false)
    {
        var id = Guid.NewGuid();
        var link = FarmerAccessLink.Create(id, _currentTenant.Id, farmerId, new string('b', FarmerAccessLink.TokenHashLength),
            "AbCdEf", FarmerLinkScope.DebtView, expiresAt, null, Guid.NewGuid());
        if (revoked)
            link.Revoke(DateTime.UtcNow, null, "test");
        await WithUnitOfWorkAsync(() => GetRequiredService<IRepository<FarmerAccessLink, Guid>>().InsertAsync(link));
        return id;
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
