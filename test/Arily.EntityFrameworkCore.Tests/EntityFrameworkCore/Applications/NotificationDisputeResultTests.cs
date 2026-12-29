using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Crm;
using Arily.Disputes;
using Arily.Enums;
using Arily.Notifications;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P1-03c: tin báo kết quả khiếu nại qua hàng đợi thông báo.</summary>
public class NotificationDisputeResultTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0912345678";

    private readonly ICurrentTenant _currentTenant;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IDisputeAppService _disputeAppService;
    private readonly DisputeManager _disputeManager;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Dispute, Guid> _disputeRepository;
    private readonly IRepository<DisputeEvent, Guid> _eventRepository;
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly IAsyncQueryableExecuter _executer;

    public NotificationDisputeResultTests()
    {
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _disputeAppService = GetRequiredService<IDisputeAppService>();
        _disputeManager = GetRequiredService<DisputeManager>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _disputeRepository = GetRequiredService<IRepository<Dispute, Guid>>();
        _eventRepository = GetRequiredService<IRepository<DisputeEvent, Guid>>();
        _settingRepository = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        _outboxRepository = GetRequiredService<IRepository<NotificationOutbox, Guid>>();
        _executer = GetRequiredService<IAsyncQueryableExecuter>();
    }

    [Fact]
    public async Task Resolve_With_Consent_Enqueues_One_Outbox_With_Version_Key()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(channelConsent: true);
            var disputeId = await CreateInReviewDisputeAsync(farmerId);

            await ResolveAsync(disputeId, DisputeOutcome.PartiallyAccepted, 50_000);

            var all = await GetOutboxesAsync();
            all.Count.ShouldBe(1);
            all[0].IdempotencyKey.ShouldBe($"dispute:{disputeId:N}:0");
            all[0].SubjectType.ShouldBe(NotificationOutbox.SubjectDisputeResult);
            all[0].TemplateCode.ShouldBe(NotificationOutbox.TemplateDisputeResultV1);
            all[0].SubjectId.ShouldBe(disputeId);
            all[0].Channel.ShouldBe(NotificationChannel.ZaloZns);

            var p = JsonSerializer.Deserialize<Dictionary<string, string>>(all[0].PayloadJson)!;
            p["result"].ShouldBe("điều chỉnh");
            p["adjust_amount"].ShouldBe("50.000đ");
            p["reason"].Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.DisputeReasonMaxLength);
            p.Values.ShouldNotContain(v => v.Contains("http"));
        }
    }

    [Fact]
    public async Task Resolve_Again_With_Same_Request_Id_Adds_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(channelConsent: true);
            var disputeId = await CreateInReviewDisputeAsync(farmerId);
            var requestId = Guid.NewGuid();

            await ResolveAsync(disputeId, DisputeOutcome.Rejected, null, requestId);
            await ResolveAsync(disputeId, DisputeOutcome.Rejected, null, requestId);

            (await GetOutboxesAsync()).Count.ShouldBe(1);

            // Gọi thẳng enqueuer lần nữa cùng trạng thái: báo AlreadyEnqueued, không thêm.
            var enqueuer = GetRequiredService<NotificationOutboxEnqueuer>();
            var status = await WithUnitOfWorkAsync(async () =>
            {
                var d = await _disputeRepository.GetAsync(disputeId);
                return (await enqueuer.EnqueueDisputeResultAsync(d)).Status;
            });
            status.ShouldBe(DisputeResultEnqueueStatus.AlreadyEnqueued);
            (await GetOutboxesAsync()).Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Reopen_Then_Resolve_Again_Enqueues_A_New_One()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(channelConsent: true);
            var disputeId = await CreateInReviewDisputeAsync(farmerId);

            await ResolveAsync(disputeId, DisputeOutcome.Rejected, null);
            await WithUnitOfWorkAsync(() =>
                _disputeManager.ReopenAsync(disputeId, DisputeActorType.Farmer, null, "chua dong y"));
            await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(disputeId, Guid.NewGuid()));
            await ResolveAsync(disputeId, DisputeOutcome.Rejected, null);

            var keys = (await GetOutboxesAsync()).Select(x => x.IdempotencyKey).OrderBy(x => x).ToList();
            keys.ShouldBe(new[] { $"dispute:{disputeId:N}:0", $"dispute:{disputeId:N}:1" });
        }
    }

    [Fact]
    public async Task Resolve_Without_Channel_Consent_Enqueues_Nothing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(channelConsent: false);
            var disputeId = await CreateInReviewDisputeAsync(farmerId);

            await ResolveAsync(disputeId, DisputeOutcome.Rejected, null);

            (await WithUnitOfWorkAsync(async () => (await _disputeRepository.GetAsync(disputeId)).Status))
                .ShouldBe(DisputeStatus.Resolved);
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Resolve_Without_Zns_Template_Falls_Back_To_PrintOnly()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var farmerId = await SetupAsync(channelConsent: true, disputeTemplate: null);
            var disputeId = await CreateInReviewDisputeAsync(farmerId);

            await ResolveAsync(disputeId, DisputeOutcome.Rejected, null);

            var all = await GetOutboxesAsync();
            all.Count.ShouldBe(1);
            all[0].Channel.ShouldBe(NotificationChannel.PrintOnly);
        }
    }

    [Fact]
    public async Task Enqueue_Failure_Does_Not_Break_Resolve()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await SetupAsync(channelConsent: true);
            // Nông dân không tồn tại: enqueuer ném EntityNotFoundException khi tải nông dân.
            var disputeId = await CreateInReviewDisputeAsync(Guid.NewGuid());

            var dto = await ResolveAsync(disputeId, DisputeOutcome.Rejected, null);

            dto.Status.ShouldBe(DisputeStatus.Resolved);
            (await GetOutboxesAsync()).Count.ShouldBe(0);
        }
    }

    [Fact]
    public void Sms_Is_Unaccented_And_Within_160_Chars_Keeping_No_And_Amount()
    {
        var longReason = new string('a', 400) + " đặc biệt";
        var model = new DisputeResultMessageModel(
            "KN-2026-000123", DisputeOutcome.PartiallyAccepted, 1_250_000m, longReason,
            "Thương lái Nguyễn Văn Đạt Thị Xã Rất Dài Tên");

        var sms = TemplateRenderer.RenderDisputeResultSms(model);

        sms.Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.SmsMaxLength);
        sms.Any(c => c > 127).ShouldBeFalse();
        sms.ShouldContain("KN-2026-000123");
        sms.ShouldContain("1.250.000d");
        sms.ShouldNotContain("http");

        var zns = TemplateRenderer.BuildDisputeResultZnsParams(model);
        zns["reason"].Length.ShouldBeLessThanOrEqualTo(TemplateRenderer.DisputeReasonMaxLength);
        zns["adjust_amount"].ShouldBe("1.250.000đ");
    }

    [Fact]
    public void Rejected_Without_Amount_Omits_Amount()
    {
        var model = new DisputeResultMessageModel("KN-2026-000001", DisputeOutcome.Rejected, null, "Khong dung", "Dat");

        TemplateRenderer.BuildDisputeResultZnsParams(model).ContainsKey("adjust_amount").ShouldBeFalse();
        TemplateRenderer.RenderDisputeResultSms(model).ShouldNotContain("so tien");
    }

    // ---------- Helpers ----------

    private Task<DisputeDto> ResolveAsync(Guid disputeId, DisputeOutcome outcome, decimal? amount, Guid? requestId = null)
        => _disputeAppService.ResolveAsync(disputeId, new ResolveDisputeDto
        {
            Outcome = outcome,
            ResolutionNote = "Ly do xu ly khieu nai cua thuong lai.",
            AdjustmentAmount = amount,
            ClientRequestId = requestId ?? Guid.NewGuid()
        });

    private async Task<Guid> CreateInReviewDisputeAsync(Guid farmerId)
    {
        var id = Guid.NewGuid();
        var dispute = Dispute.Create(
            id, _currentTenant.Id, "KN-2026-" + id.ToString("N")[..6], farmerId,
            DisputeSubjectType.WeighingTicket, Guid.NewGuid(), null, DisputeReasonQuick.WrongWeight,
            "Can thieu", DateTime.UtcNow, 48, Guid.NewGuid(), null, DisputeActorType.User, null,
            Guid.NewGuid(), out var created);
        await WithUnitOfWorkAsync(async () =>
        {
            await _disputeRepository.InsertAsync(dispute, autoSave: true);
            await _eventRepository.InsertAsync(created, autoSave: true);
        });
        await WithUnitOfWorkAsync(() => _disputeManager.AssignAsync(id, Guid.NewGuid()));
        return id;
    }

    private Task<List<NotificationOutbox>> GetOutboxesAsync() => WithUnitOfWorkAsync(async () =>
    {
        var q = await _outboxRepository.GetQueryableAsync();
        return await _executer.ToListAsync(q.OrderBy(x => x.CreationTime));
    });

    private async Task<Guid> SetupAsync(bool channelConsent, string? disputeTemplate = "tpl-dispute")
    {
        var tenantId = _currentTenant.Id;

        await WithUnitOfWorkAsync(async () =>
        {
            var setting = new TenantNotificationSetting(Guid.NewGuid(), tenantId);
            setting.Update("ZaloZns,PrintOnly", "oa-1", "tpl-ticket", 12, true, null, disputeTemplate);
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

        if (channelConsent)
        {
            await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.TicketNotification,
                Channel = ConsentChannel.ZaloZns,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });
        }

        return farmer.Id;
    }
}
