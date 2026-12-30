using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class NotificationOutboxTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0912345678";

    private sealed class FakeSender : INotificationSender
    {
        private readonly Queue<SendResult> _results;
        public int Calls { get; private set; }
        public FakeSender(params SendResult[] results) => _results = new Queue<SendResult>(results);
        public NotificationChannel Channel => NotificationChannel.ZaloZns;
        public Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct = default) => Task.FromResult(true);

        public Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(_results.Count > 0 ? _results.Dequeue() : SendResult.Ok("m-default"));
        }
    }

    private sealed class FakeResolver : INotificationSenderResolver
    {
        private readonly INotificationSender _zns;
        private readonly INotificationSender? _sms;
        public FakeResolver(INotificationSender zns, INotificationSender? sms = null)
        {
            _zns = zns;
            _sms = sms;
        }

        public INotificationSender? Resolve(NotificationChannel channel) => channel switch
        {
            NotificationChannel.ZaloZns => _zns,
            NotificationChannel.SmsBrandname => _sms,
            NotificationChannel.PrintOnly => new PrintOnlySender(),
            _ => null
        };
    }

    private readonly ICurrentTenant _currentTenant;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly IRepository<NotificationLog, Guid> _logRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IAsyncQueryableExecuter _executer;

    public NotificationOutboxTests()
    {
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _settingRepository = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        _outboxRepository = GetRequiredService<IRepository<NotificationOutbox, Guid>>();
        _logRepository = GetRequiredService<IRepository<NotificationLog, Guid>>();
        _ticketRepository = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        _executer = GetRequiredService<IAsyncQueryableExecuter>();
    }

    // ---------- Enqueue ----------

    [Fact]
    public async Task Enqueue_Creates_Exactly_One_Zns_Outbox_And_Is_Idempotent()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (_, ticketId) = await SetupAsync("ZaloZns,PrintOnly", withConsent: true);

            var outboxes = await GetOutboxesAsync();
            outboxes.Count.ShouldBe(1);
            outboxes[0].Channel.ShouldBe(NotificationChannel.ZaloZns);
            outboxes[0].Status.ShouldBe(NotificationStatus.Pending);
            outboxes[0].SubjectId.ShouldBe(ticketId);

            var enqueuer = GetRequiredService<NotificationOutboxEnqueuer>();
            var again = await WithUnitOfWorkAsync(async () =>
            {
                var ticket = await _ticketRepository.GetAsync(ticketId);
                return await enqueuer.EnqueueWeighingTicketAsync(ticket);
            });
            again.ShouldBeNull();
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Enqueue_Without_Consent_Creates_PrintOnly_And_Skipped_Log()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: false);

            var outboxes = await GetOutboxesAsync();
            outboxes.Count.ShouldBe(1);
            outboxes[0].Channel.ShouldBe(NotificationChannel.PrintOnly);

            var logs = await GetLogsAsync();
            logs.Count.ShouldBe(1);
            logs[0].Result.ShouldBe(NotificationLogResult.Skipped);
            logs[0].FailureKind.ShouldBe(NotificationFailureKind.NoConsent, $"code={logs[0].ProviderCode}");
        }
    }

    [Fact]
    public async Task Enqueue_Does_Nothing_When_Tenant_Has_No_Setting()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync(null, withConsent: true);
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Outbox_Does_Not_Store_Raw_Phone()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var o = (await GetOutboxesAsync()).Single();

            o.RecipientEncrypted.ShouldNotContain(Phone[1..]);
            o.RecipientEncrypted.ShouldNotContain("84912345678");
            o.RecipientHash.Length.ShouldBe(NotificationOutbox.RecipientHashLength);
            o.RecipientHash.ShouldNotContain(Phone[1..]);
            o.RecipientMasked.ShouldNotBe(Phone);
            o.PayloadJson.ShouldNotContain(Phone[1..]);
            (await GetLogsAsync()).ShouldAllBe(x => x.RecipientHash == o.RecipientHash);
        }
    }

    // ---------- Dispatch ----------

    [Fact]
    public async Task Dispatch_Transient_Twice_Then_Success_Has_Three_Attempts_And_Logs()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var sender = new FakeSender(
                SendResult.Fail(NotificationFailureKind.Transient, "HTTP_500"),
                SendResult.Fail(NotificationFailureKind.Transient, "HTTP_500"),
                SendResult.Ok("msg-1"));
            var dispatcher = CreateDispatcher(sender);
            var t0 = DateTime.UtcNow.AddDays(1);

            await RunAsync(dispatcher, t0);
            await RunAsync(dispatcher, t0.AddHours(1));
            await RunAsync(dispatcher, t0.AddHours(2));

            var o = (await GetOutboxesAsync()).Single();
            o.Status.ShouldBe(NotificationStatus.Sent);
            o.AttemptCount.ShouldBe(3);
            o.ProviderMessageId.ShouldBe("msg-1");
            sender.Calls.ShouldBe(3);

            var logs = await GetLogsAsync();
            logs.Count.ShouldBe(3);
            logs.Count(x => x.Result == NotificationLogResult.Failed).ShouldBe(2);
            logs.Count(x => x.Result == NotificationLogResult.Success).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Dispatch_Permanent_Failure_Falls_Back_To_PrintOnly()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var sender = new FakeSender(SendResult.Fail(NotificationFailureKind.TemplateRejected, "-129"));
            var dispatcher = CreateDispatcher(sender);
            var t0 = DateTime.UtcNow.AddDays(1);

            await RunAsync(dispatcher, t0);

            var outboxes = await GetOutboxesAsync();
            outboxes.Count.ShouldBe(2);
            var zns = outboxes.Single(x => x.Channel == NotificationChannel.ZaloZns);
            var print = outboxes.Single(x => x.Channel == NotificationChannel.PrintOnly);
            zns.Status.ShouldBe(NotificationStatus.Failed);
            print.Status.ShouldBe(NotificationStatus.Pending);
            print.CorrelationId.ShouldBe(zns.CorrelationId);

            await RunAsync(dispatcher, t0.AddMinutes(1));
            (await GetOutboxesAsync()).Single(x => x.Channel == NotificationChannel.PrintOnly)
                .Status.ShouldBe(NotificationStatus.Sent);
        }
    }

    [Fact]
    public async Task Dispatch_Permanent_Failure_With_No_Channel_Left_Becomes_DeadLetter()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns", withConsent: true);
            var sender = new FakeSender(SendResult.Fail(NotificationFailureKind.InvalidRecipient, "-118"));
            var dispatcher = CreateDispatcher(sender);

            await RunAsync(dispatcher, DateTime.UtcNow.AddDays(1));

            var outboxes = await GetOutboxesAsync();
            outboxes.Count.ShouldBe(1);
            outboxes[0].Status.ShouldBe(NotificationStatus.DeadLetter);
        }
    }

    [Fact]
    public async Task Dispatch_Cancels_When_Consent_Withdrawn_While_Pending()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, _) = await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var consents = await WithUnitOfWorkAsync(() => _consentAppService.GetListAsync(farmerId));
            var effective = consents.First(x => x.IsEffective);
            await WithUnitOfWorkAsync(() => _consentAppService.RevokeAsync(
                farmerId, effective.Id, new RevokeConsentInput { Via = ConsentCollectedVia.InApp }));

            var sender = new FakeSender();
            var dispatcher = CreateDispatcher(sender);
            await RunAsync(dispatcher, DateTime.UtcNow.AddDays(1));

            sender.Calls.ShouldBe(0);
            (await GetOutboxesAsync()).Single().Status.ShouldBe(NotificationStatus.Cancelled);
            var logs = await GetLogsAsync();
            logs.Count.ShouldBe(1);
            logs[0].Result.ShouldBe(NotificationLogResult.Skipped);
        }
    }

    [Fact]
    public async Task Tenant_Cannot_See_Other_Tenant_Outbox()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }

        using (_currentTenant.Change(Guid.NewGuid()))
        {
            (await GetOutboxesAsync()).Count.ShouldBe(0);
            (await GetLogsAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Dispatch_Stuck_Sending_At_Last_Attempt_Is_Not_Resent_On_Same_Channel()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var t0 = DateTime.UtcNow.AddDays(1);

            // Đưa outbox về Sending, AttemptCount = MaxAttempts - 1, LockedUntil đã qua.
            await WithUnitOfWorkAsync(async () =>
            {
                var o = (await _executer.ToListAsync(await _outboxRepository.GetQueryableAsync())).Single();
                for (var i = 0; i < o.MaxAttempts - 1; i++)
                    o.ScheduleRetry(t0, NotificationFailureKind.Transient, "x");
                o.Claim(t0, TimeSpan.FromMinutes(2));
                await _outboxRepository.UpdateAsync(o, autoSave: true);
            });

            var sender = new FakeSender();
            var dispatcher = CreateDispatcher(sender);
            await RunAsync(dispatcher, t0.AddMinutes(10));

            sender.Calls.ShouldBe(0);
            var outboxes = await GetOutboxesAsync();
            var zns = outboxes.Single(x => x.Channel == NotificationChannel.ZaloZns);
            zns.Status.ShouldBeOneOf(NotificationStatus.Failed, NotificationStatus.DeadLetter);
            zns.AttemptCount.ShouldBe(zns.MaxAttempts);
            // Còn PrintOnly trong danh sách kênh nên đã chuyển kênh.
            outboxes.Any(x => x.Channel == NotificationChannel.PrintOnly).ShouldBeTrue();
            (await GetLogsAsync()).Any(x => x.ProviderCode == NotificationDispatcher.PossiblyDuplicateCode).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Dispatch_Stuck_Sending_With_No_Channel_Left_Becomes_DeadLetter()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns", withConsent: true);
            var t0 = DateTime.UtcNow.AddDays(1);
            await WithUnitOfWorkAsync(async () =>
            {
                var o = (await _executer.ToListAsync(await _outboxRepository.GetQueryableAsync())).Single();
                for (var i = 0; i < o.MaxAttempts - 1; i++)
                    o.ScheduleRetry(t0, NotificationFailureKind.Transient, "x");
                o.Claim(t0, TimeSpan.FromMinutes(2));
                await _outboxRepository.UpdateAsync(o, autoSave: true);
            });

            var sender = new FakeSender();
            await RunAsync(CreateDispatcher(sender), t0.AddMinutes(10));

            sender.Calls.ShouldBe(0);
            (await GetOutboxesAsync()).Single().Status.ShouldBe(NotificationStatus.DeadLetter);
        }
    }

    // ---------- Chưa chốt giá ----------

    [Fact]
    public async Task Enqueue_With_Zero_Price_Writes_Price_Not_Set_Text_Not_Zero_Dong()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true, unitPrice: 0);
            var o = (await GetOutboxesAsync()).Single();
            // PayloadJson escape Unicode (\uXXXX) nên phải parse trước khi so.
            var p = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(o.PayloadJson)!;
            p["unit_price"].ShouldBe("Chưa chốt giá");
            p["total_amount"].ShouldBe("Chưa chốt giá");
            p.Values.ShouldNotContain("0đ");
        }
    }

    // ---------- Tranh chấp claim ----------

    [Fact]
    public async Task Two_Independent_Uows_Claiming_Same_Outbox_Second_Gets_Concurrency_Exception()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var id = (await GetOutboxesAsync()).Single().Id;
            var now = DateTime.UtcNow.AddDays(1);

            // Ambient UoW của ABP là AsyncLocal nên 2 UoW lồng nhau sẽ dùng chung 1 DbContext (cùng entity được track).
            // Để có 2 "worker" độc lập: mỗi bên đọc trong UoW riêng (đã đóng => entity detached, cùng ConcurrencyStamp cũ).
            var itemA = await WithUnitOfWorkAsync(() => _outboxRepository.GetAsync(id));
            var itemB = await WithUnitOfWorkAsync(() => _outboxRepository.GetAsync(id));
            ReferenceEquals(itemA, itemB).ShouldBeFalse();
            itemA.ConcurrencyStamp.ShouldBe(itemB.ConcurrencyStamp);

            itemA.Claim(now, NotificationDispatcher.LockDuration);
            await WithUnitOfWorkAsync(() => _outboxRepository.UpdateAsync(itemA, autoSave: true));

            itemB.Claim(now, NotificationDispatcher.LockDuration);
            await Should.ThrowAsync<Volo.Abp.Data.AbpDbConcurrencyException>(
                () => WithUnitOfWorkAsync(() => _outboxRepository.UpdateAsync(itemB, autoSave: true)));
        }
    }

    // ---------- Resend thủ công ----------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Resend_Is_Blocked_When_Source_Is_Pending_Or_Sending(bool sending)
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var id = (await GetOutboxesAsync()).Single().Id;
            if (sending)
            {
                await WithUnitOfWorkAsync(async () =>
                {
                    var o = await _outboxRepository.GetAsync(id);
                    o.Claim(DateTime.UtcNow, NotificationDispatcher.LockDuration);
                    await _outboxRepository.UpdateAsync(o, autoSave: true);
                });
            }

            var service = GetRequiredService<INotificationAppService>();
            var ex = await Should.ThrowAsync<Volo.Abp.BusinessException>(
                () => WithUnitOfWorkAsync(() => service.ResendAsync(id)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.NotificationResendInProgress);
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Resend_Without_Consent_Throws_NoConsent_And_Creates_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, _) = await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var id = (await GetOutboxesAsync()).Single().Id;
            await WithUnitOfWorkAsync(async () =>
            {
                var o = await _outboxRepository.GetAsync(id);
                o.MarkFailed(NotificationFailureKind.Permanent, "x", countAttempt: true, deadLetter: true);
                await _outboxRepository.UpdateAsync(o, autoSave: true);
            });
            var consents = await WithUnitOfWorkAsync(() => _consentAppService.GetListAsync(farmerId));
            await WithUnitOfWorkAsync(() => _consentAppService.RevokeAsync(
                farmerId, consents.First(x => x.IsEffective).Id, new RevokeConsentInput { Via = ConsentCollectedVia.InApp }));

            var service = GetRequiredService<INotificationAppService>();
            var ex = await Should.ThrowAsync<Volo.Abp.BusinessException>(
                () => WithUnitOfWorkAsync(() => service.ResendAsync(id)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.NotificationNoConsent);
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    // ---------- Giờ yên lặng ----------

    [Fact]
    public async Task Dispatch_Zns_In_Quiet_Hours_Defers_Without_Sending_Or_Counting_Attempt()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var sender = new FakeSender();
            var dispatcher = CreateDispatcher(sender, quietHours: true);
            // 22:00 giờ VN = 15:00 UTC.
            var now = new DateTime(2999, 1, 1, 15, 0, 0, DateTimeKind.Utc);

            await RunAsync(dispatcher, now);

            var o = (await GetOutboxesAsync()).Single();
            o.Status.ShouldBe(NotificationStatus.Pending);
            o.AttemptCount.ShouldBe(0);
            o.LockedUntil.ShouldBeNull();
            o.LastError.ShouldBeNull();
            sender.Calls.ShouldBe(0);
            // 06:00 VN hôm sau = 23:00 UTC cùng ngày, cộng tối đa 15 phút.
            var sixAmVn = new DateTime(2999, 1, 1, 23, 0, 0, DateTimeKind.Utc);
            o.NextAttemptAt.ShouldBeGreaterThanOrEqualTo(sixAmVn);
            o.NextAttemptAt.ShouldBeLessThanOrEqualTo(sixAmVn.AddMinutes(15));
            (await GetLogsAsync()).Count.ShouldBe(0);

            // Qua 06:15 VN thì gửi bình thường.
            await RunAsync(dispatcher, sixAmVn.AddMinutes(16));
            sender.Calls.ShouldBe(1);
            (await GetOutboxesAsync()).Single().Status.ShouldBe(NotificationStatus.Sent);
        }
    }

    [Fact]
    public async Task Dispatch_Sms_In_Quiet_Hours_Defers_To_Six_Am_Vn_Without_Sending()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, _) = await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            var smsId = Guid.NewGuid();
            var now = new DateTime(2999, 1, 1, 15, 0, 0, DateTimeKind.Utc); // 22:00 giờ VN
            await WithUnitOfWorkAsync(() => _outboxRepository.InsertAsync(NotificationOutbox.Create(
                smsId, _currentTenant.Id, Guid.NewGuid(), "sms-quiet-" + smsId, NotificationChannel.SmsBrandname,
                NotificationOutbox.TemplateWeighingTicketV1, 1, NotificationOutbox.SubjectWeighingTicket,
                Guid.NewGuid(), farmerId, "enc", new string('a', NotificationOutbox.RecipientHashLength),
                "091***678", "{}", 3, now.AddMinutes(-1))));

            var zns = new FakeSender();
            var sms = new FakeSender();
            await RunAsync(CreateDispatcher(zns, quietHours: true, sms: sms), now);

            sms.Calls.ShouldBe(0);
            var o = (await GetOutboxesAsync()).Single(x => x.Id == smsId);
            o.Status.ShouldBe(NotificationStatus.Pending);
            o.AttemptCount.ShouldBe(0);
            var sixAmVn = new DateTime(2999, 1, 1, 23, 0, 0, DateTimeKind.Utc);
            o.NextAttemptAt.ShouldBeGreaterThanOrEqualTo(sixAmVn);
            o.NextAttemptAt.ShouldBeLessThanOrEqualTo(sixAmVn.AddMinutes(15));
        }
    }

    /// <summary>Biên cửa sổ yên lặng mặc định 21:00–06:00 giờ VN ([21:00, 06:00)), kênh SMS.</summary>
    [Theory]
    [InlineData(13, 59, false)] // 20:59 VN: gửi
    [InlineData(14, 0, true)]   // 21:00 VN: hoãn
    [InlineData(22, 59, true)]  // 05:59 VN: hoãn
    [InlineData(23, 0, false)]  // 06:00 VN: gửi
    [InlineData(5, 0, false)]   // 12:00 VN: gửi
    public async Task Dispatch_Sms_Quiet_Window_Boundaries(int utcHour, int utcMinute, bool deferred)
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var (farmerId, _) = await SetupAsync("ZaloZns,PrintOnly", withConsent: true);
            await _consentAppService.GrantAsync(farmerId, new GrantConsentInput
            {
                Purpose = ConsentPurpose.TicketNotification,
                Channel = ConsentChannel.SmsBrandname,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });

            var now = new DateTime(2999, 1, 1, utcHour, utcMinute, 0, DateTimeKind.Utc);
            var smsId = Guid.NewGuid();
            await WithUnitOfWorkAsync(() => _outboxRepository.InsertAsync(NotificationOutbox.Create(
                smsId, _currentTenant.Id, Guid.NewGuid(), "sms-edge-" + smsId, NotificationChannel.SmsBrandname,
                NotificationOutbox.TemplateWeighingTicketV1, 1, NotificationOutbox.SubjectWeighingTicket,
                Guid.NewGuid(), farmerId,
                GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>().Encrypt(Phone)!,
                new string('a', NotificationOutbox.RecipientHashLength),
                "091***678", "{}", 3, now.AddMinutes(-1))));

            var sms = new FakeSender();
            // ZNS outbox từ SetupAsync (nếu có) dùng sender riêng, không ảnh hưởng đếm của SMS.
            await RunAsync(CreateDispatcher(new FakeSender(), quietHours: true, sms: sms), now);

            var o = (await GetOutboxesAsync()).Single(x => x.Id == smsId);
            if (deferred)
            {
                sms.Calls.ShouldBe(0);
                o.Status.ShouldBe(NotificationStatus.Pending);
                o.AttemptCount.ShouldBe(0);
                o.NextAttemptAt.ShouldBeGreaterThan(now);
                // Hoãn tới hết giờ yên lặng (06:00 VN = 23:00 UTC), cộng tối đa 15 phút.
                var endUtc = QuietHours.NextAllowedUtc(now);
                o.NextAttemptAt.ShouldBeGreaterThanOrEqualTo(endUtc);
                o.NextAttemptAt.ShouldBeLessThanOrEqualTo(endUtc.AddMinutes(15));
            }
            else
            {
                sms.Calls.ShouldBe(1);
                o.Status.ShouldBe(NotificationStatus.Sent);
            }
        }
    }

    // ---------- Helpers ----------

    /// <summary>Mặc định tắt giờ yên lặng để test không phụ thuộc giờ chạy; test giờ yên lặng truyền quietHours: true.</summary>
    private NotificationDispatcher CreateDispatcher(INotificationSender zns, bool quietHours = false,
        INotificationSender? sms = null)
    {
        var resolver = new FakeResolver(zns, sms);
        var enqueuer = ActivatorUtilities.CreateInstance<NotificationOutboxEnqueuer>(
            ServiceProvider, (INotificationSenderResolver)resolver);
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Notifications:QuietHours:Enabled"] = quietHours ? "true" : "false"
            })
            .Build();
        return ActivatorUtilities.CreateInstance<NotificationDispatcher>(
            ServiceProvider, enqueuer, (INotificationSenderResolver)resolver, config);
    }

    private Task RunAsync(NotificationDispatcher dispatcher, DateTime now)
        => WithUnitOfWorkAsync(() => dispatcher.ProcessDueAsync(now));

    private Task<List<NotificationOutbox>> GetOutboxesAsync() => WithUnitOfWorkAsync(async () =>
    {
        var q = await _outboxRepository.GetQueryableAsync();
        return await _executer.ToListAsync(q.OrderBy(x => x.CreationTime));
    });

    private Task<List<NotificationLog>> GetLogsAsync() => WithUnitOfWorkAsync(async () =>
    {
        var q = await _logRepository.GetQueryableAsync();
        return await _executer.ToListAsync(q.OrderBy(x => x.CreationTime));
    });

    /// <summary>channelsOrder = null: không tạo cấu hình thông báo cho tenant.</summary>
    private async Task<(Guid FarmerId, Guid TicketId)> SetupAsync(string? channelsOrder, bool withConsent, decimal unitPrice = 12_500)
    {
        var tenantId = _currentTenant.Id;

        if (channelsOrder != null)
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var setting = new TenantNotificationSetting(Guid.NewGuid(), tenantId);
                setting.Update(channelsOrder, "oa-1", "tpl-1", 12, true);
                setting.SetZnsAccessTokenEncrypted(
                    GetRequiredService<Volo.Abp.Security.Encryption.IStringEncryptionService>().Encrypt("tok")!);
                await _settingRepository.InsertAsync(setting);
            });
        }

        var farmer = new Farmer(Guid.NewGuid(), tenantId, "F-" + Guid.NewGuid().ToString("N")[..6], "Nong dan A", Phone);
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
                Purpose = ConsentPurpose.TicketNotification,
                Channel = ConsentChannel.ZaloZns,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });
        }

        var session = new CollectionSession(Guid.NewGuid(), tenantId, "S-" + Guid.NewGuid().ToString("N")[..6],
            "Phien test", DateTime.UtcNow, Guid.NewGuid()) { Status = CollectionSessionStatus.Open };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-" + Guid.NewGuid().ToString("N")[..6],
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = unitPrice
        });

        var ticket = await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-" + Guid.NewGuid().ToString("N")[..6],
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        });

        return (farmer.Id, ticket.Id);
    }
}
