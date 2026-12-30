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
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Finance;
using Arily.PriceBoard;
using Shouldly;
using Volo.Abp;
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
                         "BankAccounts", "Disputes", "PriceCommitments", "HarvestForecasts", "FarmingDiary",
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
}
