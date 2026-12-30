using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.FarmingDiaries;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.PriceBoard;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmingDiaryTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0907654321";
    private const string Ip = "198.51.100.7";

    private readonly IFarmerPortalAppService _portal;
    private readonly IFarmerAccessLinkAppService _linkAppService;
    private readonly IConsentAppService _consentAppService;
    private readonly IPrivacyPolicyAppService _policyAppService;
    private readonly IFarmingDiaryAppService _staff;
    private readonly IFarmerMediaStore _mediaStore;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _attachmentRepository;
    private readonly ICurrentTenant _currentTenant;

    public FarmingDiaryTests()
    {
        _portal = GetRequiredService<IFarmerPortalAppService>();
        _linkAppService = GetRequiredService<IFarmerAccessLinkAppService>();
        _consentAppService = GetRequiredService<IConsentAppService>();
        _policyAppService = GetRequiredService<IPrivacyPolicyAppService>();
        _staff = GetRequiredService<IFarmingDiaryAppService>();
        _mediaStore = GetRequiredService<IFarmerMediaStore>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _gardenRepository = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _attachmentRepository = GetRequiredService<IRepository<FarmingDiaryAttachment, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private record Setup(Guid TenantId, Guid FarmerId, string Secret);

    private static DateOnly TodayVn() => PriceBoardManager.ToVnDate(DateTime.UtcNow);

    private static byte[] Jpeg(int length = 64)
    {
        var b = new byte[length];
        b[0] = 0xFF; b[1] = 0xD8; b[2] = 0xFF; b[3] = 0xE0;
        return b;
    }

    private static byte[] Mp4Audio()
    {
        var b = new byte[64];
        Encoding.ASCII.GetBytes("ftypM4A ").CopyTo(b, 4);
        return b;
    }

    private static CreateFarmerDiaryEntryInput Input(Guid? gardenId = null, DateOnly? on = null, params FarmerDiaryUploadInput[] uploads)
    {
        var input = new CreateFarmerDiaryEntryInput
        {
            EventType = FarmingDiaryEventType.BonPhan,
            PerformedOn = on ?? TodayVn(),
            GardenId = gardenId,
            Note = "Bon phan NPK",
            InputName = "NPK 16-16-8",
            Dosage = "2 kg/goc"
        };
        input.Uploads.AddRange(uploads);
        return input;
    }

    private static FarmerDiaryUploadInput Photo(byte[] content) => new() { Kind = FarmingDiaryAttachmentKind.Photo, Content = content };

    private static FarmerDiaryUploadInput Voice(byte[] content) => new() { Kind = FarmingDiaryAttachmentKind.Voice, Content = content };

    private Task<FarmerPortalActionResult> Create(string secret, CreateFarmerDiaryEntryInput input)
        => WithUnitOfWorkAsync(() => _portal.CreateDiaryEntryAsync(secret, input, Ip, "test"));

    [Fact]
    public async Task Portal_Create_With_Photo_And_Voice_Stores_Files_Under_Server_Keys()
    {
        var s = await SetupAsync("A");
        using (_currentTenant.Change(s.TenantId))
        {
            var garden = await CreateGardenAsync(s.FarmerId);
            var result = await Create(s.Secret, Input(garden, null, Photo(Jpeg()), Voice(Mp4Audio())));
            result.Status.ShouldBe(FarmerLinkAccessResult.Ok);
            result.Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            var list = await WithUnitOfWorkAsync(() => _staff.GetListAsync(new GetFarmingDiaryListInput { FarmerId = s.FarmerId }));
            list.TotalCount.ShouldBe(1);
            list.Items[0].Source.ShouldBe(FarmingDiarySource.FarmerPortal);
            list.Items[0].Attachments.Count.ShouldBe(2);

            var attachments = await WithUnitOfWorkAsync(async () =>
                await AsyncExecuterToList(await _attachmentRepository.GetQueryableAsync()));
            try
            {
                foreach (var a in attachments)
                {
                    // Khoá do server sinh (Guid N), không chứa tên tệp nào.
                    a.StorageKey.Length.ShouldBe(32);
                    Guid.TryParseExact(a.StorageKey, "N", out _).ShouldBeTrue();
                    a.Sha256.Length.ShouldBe(64);
                }
                attachments.Single(a => a.Kind == FarmingDiaryAttachmentKind.Photo).ContentType.ShouldBe("image/jpeg");
                attachments.Single(a => a.Kind == FarmingDiaryAttachmentKind.Voice).ContentType.ShouldBe("audio/mp4");
            }
            finally
            {
                foreach (var a in attachments)
                    await _mediaStore.DeleteAsync(a.StorageKey);
            }
        }
    }

    [Fact]
    public async Task Portal_Create_With_Other_Farmers_Garden_Returns_NotFound()
    {
        var s = await SetupAsync("B");
        using (_currentTenant.Change(s.TenantId))
        {
            var otherFarmer = await CreateFarmerAsync("B2");
            var otherGarden = await CreateGardenAsync(otherFarmer);

            var denied = await Create(s.Secret, Input(otherGarden));
            denied.Status.ShouldBe(FarmerLinkAccessResult.NotFound);

            var list = await WithUnitOfWorkAsync(() => _staff.GetListAsync(new GetFarmingDiaryListInput()));
            list.TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Portal_Create_With_Future_Or_Too_Old_Date_Is_Rejected()
    {
        var s = await SetupAsync("C");
        using (_currentTenant.Change(s.TenantId))
        {
            (await Create(s.Secret, Input(null, TodayVn().AddDays(1)))).Outcome.ShouldBe(FarmerPortalOutcome.InvalidInput);
            (await Create(s.Secret, Input(null, TodayVn().AddDays(-366)))).Outcome.ShouldBe(FarmerPortalOutcome.InvalidInput);
            (await Create(s.Secret, Input(null, TodayVn().AddDays(-365)))).Outcome.ShouldBe(FarmerPortalOutcome.Ok);
        }
    }

    [Fact]
    public async Task Portal_Create_With_Fake_Image_Is_Rejected()
    {
        var s = await SetupAsync("D");
        using (_currentTenant.Change(s.TenantId))
        {
            // Đuôi .jpg nhưng nội dung là chữ: server chỉ nhìn magic bytes.
            var fake = Encoding.UTF8.GetBytes("<html>day khong phai anh</html>");
            var result = await Create(s.Secret, Input(null, null, Photo(fake)));
            result.Outcome.ShouldBe(FarmerPortalOutcome.DiaryFileInvalid);

            // Ảnh gửi vào ô ghi âm cũng bị từ chối.
            (await Create(s.Secret, Input(null, null, Voice(Jpeg())))).Outcome.ShouldBe(FarmerPortalOutcome.DiaryFileInvalid);

            var list = await WithUnitOfWorkAsync(() => _staff.GetListAsync(new GetFarmingDiaryListInput()));
            list.TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Portal_Create_Over_Size_Or_Count_Is_Rejected()
    {
        var s = await SetupAsync("E");
        using (_currentTenant.Change(s.TenantId))
        {
            (await Create(s.Secret, Input(null, null, Photo(Jpeg(5 * 1024 * 1024 + 1)))))
                .Outcome.ShouldBe(FarmerPortalOutcome.DiaryFileTooLarge);
            (await Create(s.Secret, Input(null, null, Voice(WithHeader(Mp4Audio(), 3 * 1024 * 1024 + 1)))))
                .Outcome.ShouldBe(FarmerPortalOutcome.DiaryFileTooLarge);
            (await Create(s.Secret, Input(null, null, Photo(Jpeg()), Photo(Jpeg()), Photo(Jpeg()), Photo(Jpeg()))))
                .Outcome.ShouldBe(FarmerPortalOutcome.DiaryTooManyFiles);
            (await Create(s.Secret, Input(null, null, Voice(Mp4Audio()), Voice(Mp4Audio()))))
                .Outcome.ShouldBe(FarmerPortalOutcome.DiaryTooManyFiles);

            var list = await WithUnitOfWorkAsync(() => _staff.GetListAsync(new GetFarmingDiaryListInput()));
            list.TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Portal_Create_Limit_Is_30_Entries_Per_Day()
    {
        var s = await SetupAsync("F");
        using (_currentTenant.Change(s.TenantId))
        {
            for (var i = 0; i < FarmingDiaryEntry.MaxEntriesPerFarmerPerDay; i++)
                (await Create(s.Secret, Input())).Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            (await Create(s.Secret, Input())).Outcome.ShouldBe(FarmerPortalOutcome.TooManyDiaryEntries);
        }
    }

    [Fact]
    public async Task Portal_Farmer_Cannot_Open_Other_Farmers_Attachment()
    {
        var a = await SetupAsync("G");
        using (_currentTenant.Change(a.TenantId))
        {
            var b = await IssueLinkForNewFarmerAsync("G2");
            (await Create(a.Secret, Input(null, null, Photo(Jpeg())))).Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            var diaryA = await WithUnitOfWorkAsync(() => _portal.GetDiaryAsync(a.Secret, null, Ip, "test"));
            var attachmentId = diaryA.Entries.Single().Attachments.Single().Id;
            var keys = (await WithUnitOfWorkAsync(async () => await AsyncExecuterToList(await _attachmentRepository.GetQueryableAsync())))
                .Select(x => x.StorageKey).ToList();
            try
            {
                var own = await WithUnitOfWorkAsync(() => _portal.OpenDiaryAttachmentAsync(a.Secret, attachmentId, Ip, "test"));
                own.Status.ShouldBe(FarmerLinkAccessResult.Ok);
                own.ContentType.ShouldBe("image/jpeg");
                own.Content!.Dispose();

                var other = await WithUnitOfWorkAsync(() => _portal.OpenDiaryAttachmentAsync(b, attachmentId, Ip, "test"));
                other.Status.ShouldBe(FarmerLinkAccessResult.NotFound);
                other.Content.ShouldBeNull();

                var diaryB = await WithUnitOfWorkAsync(() => _portal.GetDiaryAsync(b, null, Ip, "test"));
                diaryB.Entries.ShouldBeEmpty();
            }
            finally
            {
                foreach (var k in keys)
                    await _mediaStore.DeleteAsync(k);
            }
        }
    }

    [Fact]
    public async Task Staff_Csv_Has_Bom_And_No_Phone_Number()
    {
        var s = await SetupAsync("H");
        using (_currentTenant.Change(s.TenantId))
        {
            var garden = await CreateGardenAsync(s.FarmerId);
            (await Create(s.Secret, Input(garden))).Outcome.ShouldBe(FarmerPortalOutcome.Ok);

            var file = await WithUnitOfWorkAsync(() => _staff.ExportGrowingAreaRecordCsvAsync(
                new ExportGrowingAreaRecordInput { GardenId = garden }));
            using var ms = new MemoryStream();
            await file.GetStream().CopyToAsync(ms);
            var bytes = ms.ToArray();

            bytes[0].ShouldBe((byte)0xEF);
            bytes[1].ShouldBe((byte)0xBB);
            bytes[2].ShouldBe((byte)0xBF);
            var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            text.ShouldContain("NPK 16-16-8");
            text.ShouldNotContain(Phone);
            text.ShouldNotContain("Điện thoại");
        }
    }

    [Fact]
    public async Task LocalFileFarmerMediaStore_Saves_Opens_Deletes_And_Rejects_Path_Traversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "arily-media-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
                {
                    [LocalFileFarmerMediaStore.RootPathConfigKey] = root
                })
                .Build();
            var store = new LocalFileFarmerMediaStore(config);

            string key;
            using (var content = new MemoryStream(new byte[] { 1, 2, 3 }))
                key = await store.SaveAsync(content);
            Guid.TryParseExact(key, "N", out _).ShouldBeTrue();
            File.Exists(Path.Combine(root, key)).ShouldBeTrue();

            await using (var opened = await store.OpenAsync(key))
            {
                opened.ShouldNotBeNull();
                using var copy = new MemoryStream();
                await opened!.CopyToAsync(copy);
                copy.ToArray().ShouldBe(new byte[] { 1, 2, 3 });
            }

            // Khoá không hợp lệ (đường dẫn) không đọc/xoá được gì, kể cả tệp nằm ngoài thư mục gốc.
            var outside = Path.Combine(Path.GetTempPath(), "arily-outside-" + Guid.NewGuid().ToString("N"));
            await File.WriteAllTextAsync(outside, "x");
            try
            {
                var traversal = "../" + Path.GetFileName(outside);
                (await store.OpenAsync(traversal)).ShouldBeNull();
                (await store.OpenAsync(outside)).ShouldBeNull();
                await store.DeleteAsync(traversal);
                await store.DeleteAsync(outside);
                File.Exists(outside).ShouldBeTrue();
            }
            finally
            {
                File.Delete(outside);
            }

            await store.DeleteAsync(key);
            (await store.OpenAsync(key)).ShouldBeNull();
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static byte[] WithHeader(byte[] header, int length)
    {
        var b = new byte[length];
        header.AsSpan().CopyTo(b);
        return b;
    }

    private Task<System.Collections.Generic.List<FarmingDiaryAttachment>> AsyncExecuterToList(IQueryable<FarmingDiaryAttachment> query)
        => GetRequiredService<Volo.Abp.Linq.IAsyncQueryableExecuter>().ToListAsync(query);

    private async Task<Guid> CreateFarmerAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-FD-" + suffix, "Nong dan " + suffix, Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    private async Task<Guid> CreateGardenAsync(Guid farmerId)
    {
        var garden = new FarmerGarden(Guid.NewGuid(), _currentTenant.Id, farmerId, Guid.NewGuid(), "Vuon " + Guid.NewGuid().ToString("N")[..6]);
        await WithUnitOfWorkAsync(() => _gardenRepository.InsertAsync(garden));
        return garden.Id;
    }

    private async Task<string> IssueLinkForNewFarmerAsync(string suffix)
    {
        var farmerId = await CreateFarmerAsync(suffix);
        await _consentAppService.GrantAsync(farmerId, new GrantConsentInput
        {
            Purpose = ConsentPurpose.DebtView,
            Channel = ConsentChannel.WebLink,
            CollectedVia = ConsentCollectedVia.InApp,
            ClientRequestId = Guid.NewGuid()
        });
        var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
            farmerId, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
        return issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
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
            var issued = await WithUnitOfWorkAsync(() => _linkAppService.IssueAsync(
                farmerId, new IssueFarmerAccessLinkInput { ClientRequestId = Guid.NewGuid() }));
            var secret = issued.Url!.Substring(issued.Url.LastIndexOf('/') + 1);
            return new Setup(tenantId, farmerId, secret);
        }
    }
}
