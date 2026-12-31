using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.FarmingDiaries;
using Arily.Consents;
using Arily.Crm;
using Arily.Crm.Farmers;
using Arily.DataSubjects;
using Arily.Disputes;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Finance;
using Arily.PriceBoard;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class DataSubjectTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0907654321";
    private const string Ip = "198.51.100.7";

    private readonly IDataSubjectAppService _app;
    private readonly IFarmerAppService _farmerApp;
    private readonly IFarmerPortalAppService _portal;
    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IFarmerMediaStore _mediaStore;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<ConsentRecord, Guid> _consentRepository;
    private readonly IRepository<FarmerAccessLink, Guid> _linkRepository;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _attachmentRepository;
    private readonly IRepository<FarmingDiaryEntry, Guid> _entryRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IRepository<DataSubjectRequest, Guid> _requestRepository;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly ICurrentTenant _currentTenant;

    public DataSubjectTests()
    {
        _app = GetRequiredService<IDataSubjectAppService>();
        _farmerApp = GetRequiredService<IFarmerAppService>();
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _mediaStore = GetRequiredService<IFarmerMediaStore>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _gardenRepository = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _consentRepository = GetRequiredService<IRepository<ConsentRecord, Guid>>();
        _linkRepository = GetRequiredService<IRepository<FarmerAccessLink, Guid>>();
        _attachmentRepository = GetRequiredService<IRepository<FarmingDiaryAttachment, Guid>>();
        _entryRepository = GetRequiredService<IRepository<FarmingDiaryEntry, Guid>>();
        _orderRepository = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _ticketRepository = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _requestRepository = GetRequiredService<IRepository<DataSubjectRequest, Guid>>();
        _executer = GetRequiredService<IAsyncQueryableExecuter>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private record Setup(Guid TenantId, Guid FarmerId, string Code, string Secret, string[] StorageKeys);

    private static byte[] Jpeg()
    {
        var b = new byte[64];
        b[0] = 0xFF; b[1] = 0xD8; b[2] = 0xFF; b[3] = 0xE0;
        return b;
    }

    private static byte[] Mp4Audio()
    {
        var b = new byte[64];
        Encoding.ASCII.GetBytes("ftypM4A ").CopyTo(b, 4);
        return b;
    }

    /// <summary>Dựng 1 nông dân đủ dữ liệu: vườn, consent, link, đơn + phiếu cân + sổ nợ, nhật ký có ảnh và giọng nói.</summary>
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

            var code = "F-DS-" + suffix;
            var farmer = new Farmer(Guid.NewGuid(), tenantId, code, "Nong dan " + suffix, Phone)
            {
                Address = "12 Duong Lang, Dak Lak",
                Note = "Ghi chu rieng tu",
                Latitude = 12.6,
                Longitude = 108.0
            };
            await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

            var garden = new FarmerGarden(Guid.NewGuid(), tenantId, farmer.Id, Guid.NewGuid(), "Vuon rieng cua ong A")
            {
                Latitude = 12.61,
                Longitude = 108.01,
                Address = "Thon 3, Dak Lak",
                AreaHectare = 2.5m
            };
            await WithUnitOfWorkAsync(() => _gardenRepository.InsertAsync(garden));

            await _consentAppService.GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.DebtView,
                Channel = ConsentChannel.WebLink,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });
            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmer.Id, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);

            await WithUnitOfWorkAsync(async () =>
            {
                var order = new PurchaseOrder(Guid.NewGuid(), tenantId, Guid.NewGuid(), farmer.Id, Guid.NewGuid(), "PO-DS-" + suffix, DateTime.UtcNow);
                await _orderRepository.InsertAsync(order);
                await _ticketRepository.InsertAsync(new WeighingTicket(Guid.NewGuid(), tenantId, order.Id, "WT-DS-" + suffix + "-1", 1000m, 100m, DateTime.UtcNow));
                await _ticketRepository.InsertAsync(new WeighingTicket(Guid.NewGuid(), tenantId, order.Id, "WT-DS-" + suffix + "-2", 800m, 80m, DateTime.UtcNow));
                await _ledgerRepository.InsertAsync(new FarmerDebtLedger(Guid.NewGuid(), tenantId, farmer.Id, FarmerDebtLedgerType.Purchase, 5_000_000m, 5_000_000m, DateTime.UtcNow));
                await _ledgerRepository.InsertAsync(new FarmerDebtLedger(Guid.NewGuid(), tenantId, farmer.Id, FarmerDebtLedgerType.Advance, -1_000_000m, 4_000_000m, DateTime.UtcNow));
            });

            var diary = new CreateFarmerDiaryEntryInput
            {
                EventType = FarmingDiaryEventType.BonPhan,
                PerformedOn = PriceBoardManager.ToVnDate(DateTime.UtcNow),
                GardenId = garden.Id,
                Note = "Bon phan NPK",
                InputName = "NPK 16-16-8",
                Dosage = "2 kg/goc"
            };
            diary.Uploads.Add(new FarmerDiaryUploadInput { Kind = FarmingDiaryAttachmentKind.Photo, Content = Jpeg() });
            diary.Uploads.Add(new FarmerDiaryUploadInput { Kind = FarmingDiaryAttachmentKind.Voice, Content = Mp4Audio() });
            var created = await WithUnitOfWorkAsync(() => _portal.CreateDiaryEntryAsync(secret, diary, Ip, "test"));
            created.Status.ShouldBe(FarmerLinkAccessResult.Ok);

            var keys = await WithUnitOfWorkAsync(async () =>
                (await _executer.ToListAsync((await _attachmentRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmer.Id)))
                .Select(x => x.StorageKey).ToArray());
            keys.Length.ShouldBe(2);

            return new Setup(tenantId, farmer.Id, code, secret, keys);
        }
    }

    private async Task<JsonDocument> ExportJsonAsync(Guid farmerId)
    {
        var content = await WithUnitOfWorkAsync(() => _app.ExportAsync(farmerId));
        content.ContentType.ShouldContain("application/json");
        using var stream = content.GetStream();
        return await JsonDocument.ParseAsync(stream);
    }

    private async Task<decimal> TotalDebtAsync(Guid farmerId)
        => await WithUnitOfWorkAsync(async () =>
            (await _executer.ToListAsync((await _ledgerRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)))
            .Sum(x => x.Amount));

    private async Task<int> TicketCountAsync(Guid farmerId)
        => await WithUnitOfWorkAsync(async () =>
        {
            var orderIds = (await _orderRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).Select(x => x.Id);
            return await _executer.CountAsync((await _ticketRepository.GetQueryableAsync()).Where(x => orderIds.Contains(x.PurchaseOrderId)));
        });

    [Fact]
    public async Task Export_Contains_All_Groups_With_Full_Phone_And_Writes_Audit_Without_Content()
    {
        var s = await SetupAsync("A");
        using (_currentTenant.Change(s.TenantId))
        {
            using var doc = await ExportJsonAsync(s.FarmerId);
            var root = doc.RootElement;

            root.GetProperty("Farmer").GetProperty("PhoneNumber").GetString().ShouldBe(Phone);
            foreach (var group in new[]
                     {
                         "Gardens", "Consents", "PurchaseOrders", "WeighingTickets", "Advances", "Payments", "DebtLedger",
                         "BankAccounts", "Disputes", "PriceCommitments", "HarvestForecasts", "CreditStatementIssues", "FarmingDiary",
                         "AccessLinks", "LinkAccessLogs", "Messages"
                     })
            {
                root.TryGetProperty(group, out var g).ShouldBeTrue(group);
                g.GetProperty("Truncated").GetBoolean().ShouldBeFalse(group);
                g.GetProperty("Items").ValueKind.ShouldBe(JsonValueKind.Array);
            }

            root.GetProperty("Gardens").GetProperty("Items").GetArrayLength().ShouldBe(1);
            root.GetProperty("Consents").GetProperty("Items").GetArrayLength().ShouldBe(1);
            root.GetProperty("PurchaseOrders").GetProperty("Items").GetArrayLength().ShouldBe(1);
            root.GetProperty("WeighingTickets").GetProperty("Items").GetArrayLength().ShouldBe(2);
            root.GetProperty("DebtLedger").GetProperty("Items").GetArrayLength().ShouldBe(2);
            root.GetProperty("AccessLinks").GetProperty("Items").GetArrayLength().ShouldBe(1);

            // Nhật ký: chỉ siêu dữ liệu tệp, không có khoá lưu trữ.
            var diary = root.GetProperty("FarmingDiary").GetProperty("Items")[0];
            diary.GetProperty("Entries").GetArrayLength().ShouldBe(1);
            diary.GetProperty("Files").GetArrayLength().ShouldBe(2);
            foreach (var key in s.StorageKeys)
                root.GetRawText().ShouldNotContain(key);

            var audits = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _requestRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            audits.Count.ShouldBe(1);
            audits[0].Type.ShouldBe(DataSubjectRequestType.Export);
            audits[0].TenantId.ShouldBe(s.TenantId);
        }
    }

    [Fact]
    public async Task Export_Farmer_Of_Another_Tenant_Is_NotFound()
    {
        var a = await SetupAsync("B1");
        var b = await SetupAsync("B2");
        using (_currentTenant.Change(b.TenantId))
        {
            await Should.ThrowAsync<EntityNotFoundException>(() => WithUnitOfWorkAsync(() => _app.ExportAsync(a.FarmerId)));
        }
    }

    [Fact]
    public async Task Anonymize_Overwrites_Pii_Withdraws_Consent_Revokes_Link_Deletes_Files_Keeps_Numbers()
    {
        var s = await SetupAsync("C");
        using (_currentTenant.Change(s.TenantId))
        {
            var debtBefore = await TotalDebtAsync(s.FarmerId);
            var ticketsBefore = await TicketCountAsync(s.FarmerId);
            ticketsBefore.ShouldBe(2);
            foreach (var key in s.StorageKeys)
                (await _mediaStore.OpenAsync(key)).ShouldNotBeNull();

            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, new AnonymizeFarmerInput
            {
                ConfirmFarmerCode = s.Code,
                Reason = "Nong dan yeu cau xoa du lieu"
            }));

            var farmer = await WithUnitOfWorkAsync(() => _farmerRepository.GetAsync(s.FarmerId));
            farmer.IsAnonymized.ShouldBeTrue();
            farmer.AnonymizedAt.ShouldNotBeNull();
            farmer.FullName.ShouldBe("Đã ẩn danh");
            farmer.PhoneNumber.ShouldBe("ANON-" + s.FarmerId.ToString()[..8]);
            farmer.Address.ShouldBeNull();
            farmer.Note.ShouldBeNull();
            farmer.Latitude.ShouldBeNull();
            farmer.Longitude.ShouldBeNull();

            var gardens = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _gardenRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            gardens.Count.ShouldBe(1);
            gardens[0].GardenName.ShouldBe("Vườn 1");
            gardens[0].AreaHectare.ShouldBe(2.5m);
            gardens[0].Latitude.ShouldBeNull();
            gardens[0].Longitude.ShouldBeNull();
            gardens[0].Address.ShouldBeNull();
            gardens[0].BoundaryGeoJson.ShouldBeNull();

            var consents = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _consentRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            consents.ShouldNotBeEmpty();
            consents.ShouldAllBe(c => c.WithdrawnAt != null);

            var links = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _linkRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            links.ShouldNotBeEmpty();
            links.ShouldAllBe(l => l.RevokedAt != null);

            foreach (var key in s.StorageKeys)
                (await _mediaStore.OpenAsync(key)).ShouldBeNull();
            var attachments = await WithUnitOfWorkAsync(async () =>
                await _executer.CountAsync((await _attachmentRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            attachments.ShouldBe(0);
            var entries = await WithUnitOfWorkAsync(async () =>
                await _executer.CountAsync((await _entryRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            entries.ShouldBe(0);

            (await TotalDebtAsync(s.FarmerId)).ShouldBe(debtBefore);
            (await TicketCountAsync(s.FarmerId)).ShouldBe(ticketsBefore);

            var audits = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _requestRepository.GetQueryableAsync())
                    .Where(x => x.FarmerId == s.FarmerId && x.Type == DataSubjectRequestType.Anonymize)));
            audits.Count.ShouldBe(1);

            // Export vẫn chạy trên nông dân đã ẩn danh và trả dữ liệu đã ghi đè.
            using var doc = await ExportJsonAsync(s.FarmerId);
            doc.RootElement.GetProperty("Farmer").GetProperty("FullName").GetString().ShouldBe("Đã ẩn danh");
            doc.RootElement.GetProperty("DebtLedger").GetProperty("Items").GetArrayLength().ShouldBe(2);
        }
    }

    [Fact]
    public async Task Anonymize_Scrubs_Free_Text_Of_Disputes_Commitments_Forecasts_Consent_And_Revokes_Active_Credit_Statements()
    {
        var s = await SetupAsync("G");
        using (_currentTenant.Change(s.TenantId))
        {
            var disputeRepo = GetRequiredService<IRepository<Dispute, Guid>>();
            var eventRepo = GetRequiredService<IRepository<DisputeEvent, Guid>>();
            var commitmentRepo = GetRequiredService<IRepository<PriceCommitment, Guid>>();
            var forecastRepo = GetRequiredService<IRepository<HarvestForecast, Guid>>();
            var issueRepo = GetRequiredService<IRepository<CreditStatementIssue, Guid>>();

            var now = DateTime.UtcNow;
            var today = PriceBoardManager.ToVnDate(now);

            // Consent có tham chiếu tệp bằng chứng.
            await _consentAppService.GrantAsync(s.FarmerId, new GrantConsentInput
            {
                Purpose = ConsentPurpose.Marketing,
                Channel = ConsentChannel.Any,
                CollectedVia = ConsentCollectedVia.Paper,
                EvidenceBlobName = "evidence-g.jpg",
                EvidenceNote = "Ong A ky tai nha",
                ClientRequestId = Guid.NewGuid()
            });

            var disputeId = Guid.NewGuid();
            var farmerEventId = Guid.NewGuid();
            var staffEventId = Guid.NewGuid();
            var commitmentId = Guid.NewGuid();
            var forecastId = Guid.NewGuid();
            var activeIssueId = Guid.NewGuid();
            var revokedIssueId = Guid.NewGuid();

            await WithUnitOfWorkAsync(async () =>
            {
                var dispute = Dispute.Create(
                    disputeId, s.TenantId, "KN-G-1", s.FarmerId, DisputeSubjectType.PurchaseOrder, Guid.NewGuid(), null,
                    DisputeReasonQuick.Other, "Goi 0911 222 333 gap", now, 48, Guid.NewGuid(), null,
                    DisputeActorType.Farmer, null, Guid.NewGuid(), out var created);
                await disputeRepo.InsertAsync(dispute);
                await eventRepo.InsertAsync(created);
                await eventRepo.InsertAsync(new DisputeEvent(farmerEventId, s.TenantId, disputeId, DisputeEventType.Reopened,
                    DisputeActorType.Farmer, null, DisputeStatus.Resolved, DisputeStatus.Reopened, "Ghi chu cua nong dan"));
                await eventRepo.InsertAsync(new DisputeEvent(staffEventId, s.TenantId, disputeId, DisputeEventType.Note,
                    DisputeActorType.User, Guid.NewGuid(), DisputeStatus.Open, DisputeStatus.Open, "Ghi chu noi bo"));

                var commitment = new PriceCommitment(commitmentId, s.TenantId, "GH-G-1", s.FarmerId, Guid.NewGuid(), null,
                    50_000m, 1000m, today, today.AddDays(5), "Ghi chu gia hen");
                commitment.Send(now, today);
                commitment.Confirm(now, today, "iphash-commit");
                await commitmentRepo.InsertAsync(commitment);

                var forecast = new HarvestForecast(forecastId, s.TenantId, s.FarmerId, null, Guid.NewGuid(),
                    today, today.AddDays(5), 2000m, "Ghi chu du bao", HarvestForecastSource.Portal, "iphash-forecast", today);
                await forecastRepo.InsertAsync(forecast);

                await issueRepo.InsertAsync(new CreditStatementIssue(activeIssueId, s.TenantId, s.FarmerId, "ST-G-ACTIVE",
                    today.AddMonths(-3), today, 5_000_000m, 1_000_000m, 4_000_000m, new string('a', 64), "SIG1", now));
                var revoked = new CreditStatementIssue(revokedIssueId, s.TenantId, s.FarmerId, "ST-G-REVOKED",
                    today.AddMonths(-3), today, 1m, 1m, 0m, new string('b', 64), "SIG2", now);
                revoked.Revoke(now, "Nong dan tu thu hoi");
                await issueRepo.InsertAsync(revoked);
            });

            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, new AnonymizeFarmerInput
            {
                ConfirmFarmerCode = s.Code,
                Reason = "Yeu cau"
            }));

            // Consent: bỏ tham chiếu tệp và ghi chú.
            var consents = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _consentRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            consents.ShouldAllBe(c => c.EvidenceBlobName == null && c.EvidenceNote == null);

            // Khiếu nại: xoá ghi chú nông dân, giữ trạng thái; sự kiện của nông dân xoá ghi chú, của nhân viên giữ.
            var d = await WithUnitOfWorkAsync(() => disputeRepo.GetAsync(disputeId));
            d.FarmerNote.ShouldBeNull();
            d.DisputeNo.ShouldBe("KN-G-1");
            d.Status.ShouldBe(DisputeStatus.Open);
            (await WithUnitOfWorkAsync(() => eventRepo.GetAsync(farmerEventId))).Note.ShouldBeNull();
            (await WithUnitOfWorkAsync(() => eventRepo.GetAsync(staffEventId))).Note.ShouldBe("Ghi chu noi bo");

            // Giá hẹn: xoá chữ và hash IP, giữ giá, ngày, trạng thái.
            var c1 = await WithUnitOfWorkAsync(() => commitmentRepo.GetAsync(commitmentId));
            c1.Note.ShouldBeNull();
            c1.RejectReason.ShouldBeNull();
            c1.CancelReason.ShouldBeNull();
            c1.ConfirmedIpHash.ShouldBeNull();
            c1.PricePerKg.ShouldBe(50_000m);
            c1.EstimatedKg.ShouldBe(1000m);
            c1.HarvestFrom.ShouldBe(today);
            c1.Status.ShouldBe(PriceCommitmentStatus.Confirmed);

            // Dự báo: xoá ghi chú và hash IP, giữ ngày, sản lượng.
            var f1 = await WithUnitOfWorkAsync(() => forecastRepo.GetAsync(forecastId));
            f1.Note.ShouldBeNull();
            f1.ReportedIpHash.ShouldBeNull();
            f1.EstimatedKg.ShouldBe(2000m);
            f1.ExpectedFrom.ShouldBe(today);
            f1.Status.ShouldBe(HarvestForecastStatus.Active);

            // Bản sao sổ: bản còn hiệu lực bị thu hồi với lý do cố định, bản đã thu hồi giữ nguyên lý do cũ, số liệu giữ.
            var active = await WithUnitOfWorkAsync(() => issueRepo.GetAsync(activeIssueId));
            active.RevokedAt.ShouldNotBeNull();
            active.RevokeReason.ShouldBe(DataSubjectAppService.CreditStatementRevokeReasonOnAnonymize);
            active.TotalGoodsAmount.ShouldBe(5_000_000m);
            active.ReferenceNo.ShouldBe("ST-G-ACTIVE");
            var old = await WithUnitOfWorkAsync(() => issueRepo.GetAsync(revokedIssueId));
            old.RevokeReason.ShouldBe("Nong dan tu thu hoi");

            // Export vẫn có các mục mới.
            using var doc = await ExportJsonAsync(s.FarmerId);
            var root = doc.RootElement;
            root.GetProperty("Disputes").GetProperty("Items").GetArrayLength().ShouldBe(1);
            root.GetProperty("PriceCommitments").GetProperty("Items").GetArrayLength().ShouldBe(1);
            root.GetProperty("HarvestForecasts").GetProperty("Items").GetArrayLength().ShouldBe(1);
            root.GetProperty("CreditStatementIssues").GetProperty("Items").GetArrayLength().ShouldBe(2);
            var raw = root.GetRawText();
            raw.ShouldNotContain("SIG1");
            raw.ShouldNotContain("iphash-");
        }
    }

    [Fact]
    public async Task Export_Includes_New_Groups_With_Rows_Before_Anonymize()
    {
        var s = await SetupAsync("H");
        using (_currentTenant.Change(s.TenantId))
        {
            var disputeRepo = GetRequiredService<IRepository<Dispute, Guid>>();
            var commitmentRepo = GetRequiredService<IRepository<PriceCommitment, Guid>>();
            var forecastRepo = GetRequiredService<IRepository<HarvestForecast, Guid>>();
            var issueRepo = GetRequiredService<IRepository<CreditStatementIssue, Guid>>();
            var now = DateTime.UtcNow;
            var today = PriceBoardManager.ToVnDate(now);

            await WithUnitOfWorkAsync(async () =>
            {
                var dispute = Dispute.Create(
                    Guid.NewGuid(), s.TenantId, "KN-H-1", s.FarmerId, DisputeSubjectType.PurchaseOrder, Guid.NewGuid(), null,
                    DisputeReasonQuick.WrongWeight, "Ghi chu", now, 48, Guid.NewGuid(), null,
                    DisputeActorType.Farmer, null, Guid.NewGuid(), out _);
                await disputeRepo.InsertAsync(dispute);
                await commitmentRepo.InsertAsync(new PriceCommitment(Guid.NewGuid(), s.TenantId, "GH-H-1", s.FarmerId,
                    Guid.NewGuid(), null, 40_000m, null, today, today.AddDays(3), null));
                await forecastRepo.InsertAsync(new HarvestForecast(Guid.NewGuid(), s.TenantId, s.FarmerId, null, Guid.NewGuid(),
                    today, today.AddDays(3), null, null, HarvestForecastSource.Staff, null, today));
                await issueRepo.InsertAsync(new CreditStatementIssue(Guid.NewGuid(), s.TenantId, s.FarmerId, "ST-H-1",
                    today.AddMonths(-3), today, 1m, 1m, 0m, new string('c', 64), "SIGH", now));
            });

            using var doc = await ExportJsonAsync(s.FarmerId);
            var root = doc.RootElement;
            foreach (var group in new[] { "Disputes", "PriceCommitments", "HarvestForecasts", "CreditStatementIssues" })
                root.GetProperty(group).GetProperty("Items").GetArrayLength().ShouldBe(1, group);
            root.GetRawText().ShouldNotContain("SIGH");
        }
    }

    private async Task<Guid> InsertLinkLogsAsync(Setup s, int count)
    {
        var logRepo = GetRequiredService<IRepository<FarmerLinkAccessLog, Guid>>();
        var linkId = await WithUnitOfWorkAsync(async () =>
            (await _executer.ToListAsync((await _linkRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)))
            .First().Id);
        await WithUnitOfWorkAsync(async () =>
        {
            for (var i = 0; i < count; i++)
                await logRepo.InsertAsync(FarmerLinkAccessLog.Create(
                    Guid.NewGuid(), s.TenantId, linkId, FarmerLinkAccessResult.Ok, "IPHASH-MARKER-" + i, "UA-MARKER-" + i));
        });
        return linkId;
    }

    [Fact]
    public async Task Export_Link_Access_Logs_Has_Count_And_Time_But_No_Ip_Or_UserAgent()
    {
        var s = await SetupAsync("L1");
        using (_currentTenant.Change(s.TenantId))
        {
            await InsertLinkLogsAsync(s, 3);

            using var doc = await ExportJsonAsync(s.FarmerId);
            var group = doc.RootElement.GetProperty("LinkAccessLogs");
            group.GetProperty("TotalCount").GetInt32().ShouldBeGreaterThanOrEqualTo(3);
            group.GetProperty("Items").GetArrayLength().ShouldBeGreaterThanOrEqualTo(3);

            var raw = group.GetRawText();
            raw.ShouldContain("CreationTime");
            raw.ShouldNotContain("IPHASH-MARKER");
            raw.ShouldNotContain("UA-MARKER");
            raw.ToLowerInvariant().ShouldNotContain("iphash");
            raw.ToLowerInvariant().ShouldNotContain("useragent");
        }
    }

    [Fact]
    public async Task Anonymize_Scrubs_Link_Access_Log_Identifiers_But_Keeps_Time_And_Result()
    {
        var s = await SetupAsync("L2");
        using (_currentTenant.Change(s.TenantId))
        {
            var logRepo = GetRequiredService<IRepository<FarmerLinkAccessLog, Guid>>();
            var linkId = await InsertLinkLogsAsync(s, 2);

            var before = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await logRepo.GetQueryableAsync()).Where(x => x.LinkId == linkId)));
            before.Count.ShouldBeGreaterThanOrEqualTo(2);
            before.Any(x => x.IpHash != null).ShouldBeTrue();
            var snapshot = before.ToDictionary(x => x.Id, x => (x.Result, x.CreationTime));

            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, new AnonymizeFarmerInput
            {
                ConfirmFarmerCode = s.Code,
                Reason = "Nong dan yeu cau xoa du lieu"
            }));

            var after = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await logRepo.GetQueryableAsync()).Where(x => x.LinkId == linkId)));
            after.Count.ShouldBe(before.Count);
            foreach (var log in after)
            {
                log.IpHash.ShouldBeNull();
                log.UserAgent.ShouldBeNull();
                log.Result.ShouldBe(snapshot[log.Id].Result);
                log.CreationTime.ShouldBe(snapshot[log.Id].CreationTime);
            }
        }
    }

    [Fact]
    public async Task Anonymize_Twice_Throws_AlreadyAnonymized()
    {
        var s = await SetupAsync("D");
        using (_currentTenant.Change(s.TenantId))
        {
            var input = new AnonymizeFarmerInput { ConfirmFarmerCode = s.Code, Reason = "Yeu cau" };
            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, input));

            var ex = await Should.ThrowAsync<BusinessException>(
                () => WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, input)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.DataSubjectAlreadyAnonymized);
        }
    }

    [Fact]
    public async Task Anonymize_With_Wrong_Confirm_Code_Throws_And_Changes_Nothing()
    {
        var s = await SetupAsync("E");
        using (_currentTenant.Change(s.TenantId))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _app.AnonymizeAsync(
                s.FarmerId, new AnonymizeFarmerInput { ConfirmFarmerCode = "SAI-MA", Reason = "Yeu cau" })));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.DataSubjectConfirmCodeMismatch);

            var farmer = await WithUnitOfWorkAsync(() => _farmerRepository.GetAsync(s.FarmerId));
            farmer.IsAnonymized.ShouldBeFalse();
            farmer.PhoneNumber.ShouldBe(Phone);
            foreach (var key in s.StorageKeys)
                (await _mediaStore.OpenAsync(key)).ShouldNotBeNull();
        }
    }

    [Fact]
    public async Task Update_Anonymized_Farmer_Throws()
    {
        var s = await SetupAsync("F");
        using (_currentTenant.Change(s.TenantId))
        {
            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, new AnonymizeFarmerInput
            {
                ConfirmFarmerCode = s.Code,
                Reason = "Yeu cau"
            }));

            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _farmerApp.UpdateAsync(
                s.FarmerId, new CreateUpdateFarmerDto { Code = s.Code, FullName = "Ten moi", PhoneNumber = "0911222333" })));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerAnonymizedCannotUpdate);
        }
    }

    [Fact]
    public async Task Anonymize_Scrubs_Seller_On_Purchase_Statement_Lines_Keeps_Amounts()
    {
        var s = await SetupAsync("G");
        var statements = GetRequiredService<IRepository<PurchaseStatement, Guid>>();
        var lines = GetRequiredService<IRepository<PurchaseStatementLine, Guid>>();
        using (_currentTenant.Change(s.TenantId))
        {
            var lineId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var orderId = await _executer.FirstAsync(
                    (await _orderRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId).Select(x => x.Id));
                var statement = new PurchaseStatement(Guid.NewGuid(), s.TenantId, "BK-DS-G",
                    new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), null, null, null);
                await statements.InsertAsync(statement);
                await lines.InsertAsync(new PurchaseStatementLine(lineId, s.TenantId, statement.Id, 1, orderId,
                    new DateOnly(2026, 12, 15), "Nong dan G", "12 Duong Lang, Dak Lak", "Ca phe", 100m, 50_000m, 5_000_000m));
            });

            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, new AnonymizeFarmerInput
            {
                ConfirmFarmerCode = s.Code,
                Reason = "Nong dan yeu cau xoa du lieu"
            }));

            var line = await WithUnitOfWorkAsync(() => lines.GetAsync(lineId));
            line.SellerName.ShouldBe(Farmer.AnonymizedFullName);
            line.SellerAddress.ShouldBeNull();
            line.ItemName.ShouldBe("Ca phe");
            line.QuantityKg.ShouldBe(100m);
            line.Amount.ShouldBe(5_000_000m);
        }
    }

    [Fact]
    public async Task Anonymize_Soft_Deleted_Farmer_And_Garden()
    {
        var s = await SetupAsync("H");
        var dataFilter = GetRequiredService<IDataFilter>();
        using (_currentTenant.Change(s.TenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var gardens = await _executer.ToListAsync(
                    (await _gardenRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId));
                await _gardenRepository.DeleteManyAsync(gardens);
                await _farmerRepository.DeleteAsync(s.FarmerId);
            });

            await WithUnitOfWorkAsync(() => _app.AnonymizeAsync(s.FarmerId, new AnonymizeFarmerInput
            {
                ConfirmFarmerCode = s.Code,
                Reason = "Nong dan yeu cau xoa du lieu"
            }));

            using (dataFilter.Disable<ISoftDelete>())
            {
                var farmer = await WithUnitOfWorkAsync(() => _farmerRepository.GetAsync(s.FarmerId));
                farmer.IsDeleted.ShouldBeTrue();
                farmer.IsAnonymized.ShouldBeTrue();
                farmer.FullName.ShouldBe(Farmer.AnonymizedFullName);
                farmer.Address.ShouldBeNull();

                var gardens = await WithUnitOfWorkAsync(async () =>
                    await _executer.ToListAsync((await _gardenRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
                gardens.Count.ShouldBe(1);
                gardens[0].IsDeleted.ShouldBeTrue();
                gardens[0].GardenName.ShouldBe("Vườn 1");
                gardens[0].Latitude.ShouldBeNull();
                gardens[0].Address.ShouldBeNull();
            }

            var consents = await WithUnitOfWorkAsync(async () =>
                await _executer.ToListAsync((await _consentRepository.GetQueryableAsync()).Where(x => x.FarmerId == s.FarmerId)));
            consents.ShouldNotBeEmpty();
            consents.ShouldAllBe(c => c.WithdrawnAt != null);
        }
    }

    [Theory]
    [InlineData(typeof(Farmer), nameof(Farmer.PhoneNumber))]
    [InlineData(typeof(Farmer), nameof(Farmer.Address))]
    [InlineData(typeof(Farmer), nameof(Farmer.Latitude))]
    [InlineData(typeof(Farmer), nameof(Farmer.Longitude))]
    [InlineData(typeof(Customer), nameof(Customer.PhoneNumber))]
    [InlineData(typeof(Customer), nameof(Customer.Address))]
    [InlineData(typeof(FarmerGarden), nameof(FarmerGarden.Latitude))]
    [InlineData(typeof(FarmerGarden), nameof(FarmerGarden.Longitude))]
    [InlineData(typeof(FarmerGarden), nameof(FarmerGarden.BoundaryGeoJson))]
    public void Encrypted_Pii_Properties_Are_Excluded_From_Entity_History(Type entity, string property)
    {
        var prop = entity.GetProperty(property)!;
        prop.IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
    }
}
