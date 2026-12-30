using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Enums;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.Uow;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerMediaOrphanCleanerTests : ArilyEntityFrameworkCoreTestBase
{
    private static (string Root, LocalFileFarmerMediaStore Store) NewStore()
    {
        var root = Path.Combine(Path.GetTempPath(), "arily-orphan-test-" + Guid.NewGuid().ToString("N"));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [LocalFileFarmerMediaStore.RootPathConfigKey] = root })
            .Build();
        return (root, new LocalFileFarmerMediaStore(config));
    }

    private FarmerMediaOrphanCleaner NewCleaner(IFarmerMediaStore store) => new(
        store,
        GetRequiredService<IRepository<FarmingDiaryAttachment, Guid>>(),
        GetRequiredService<IAsyncQueryableExecuter>(),
        GetRequiredService<IDataFilter>(),
        GetRequiredService<IUnitOfWorkManager>());

    private static async Task<string> SaveAgedAsync(LocalFileFarmerMediaStore store, string root, TimeSpan age, DateTime nowUtc)
    {
        string key;
        using (var content = new MemoryStream(new byte[] { 1, 2, 3 }))
            key = await store.SaveAsync(content);
        File.SetLastWriteTimeUtc(Path.Combine(root, key), nowUtc - age);
        return key;
    }

    [Fact]
    public async Task Old_Orphan_Deleted_New_Orphan_And_Referenced_File_Kept()
    {
        var (root, store) = NewStore();
        try
        {
            var now = DateTime.UtcNow;
            var oldOrphan = await SaveAgedAsync(store, root, TimeSpan.FromHours(30), now);
            var newOrphan = await SaveAgedAsync(store, root, TimeSpan.FromHours(2), now);
            var oldReferenced = await SaveAgedAsync(store, root, TimeSpan.FromHours(72), now);

            await WithUnitOfWorkAsync(async () =>
            {
                var repo = GetRequiredService<IRepository<FarmingDiaryAttachment, Guid>>();
                await repo.InsertAsync(new FarmingDiaryAttachment(
                    Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), FarmingDiaryAttachmentKind.Photo,
                    oldReferenced, "image/jpeg", 3, new string('a', 64)), autoSave: true);
            });

            var deleted = await NewCleaner(store).CleanAsync(now);

            deleted.ShouldBe(1);
            File.Exists(Path.Combine(root, oldOrphan)).ShouldBeFalse();
            File.Exists(Path.Combine(root, newOrphan)).ShouldBeTrue();
            File.Exists(Path.Combine(root, oldReferenced)).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Respects_Max_Deletes_Per_Run_And_Ignores_Foreign_Names_And_Subfolders()
    {
        var (root, store) = NewStore();
        try
        {
            var now = DateTime.UtcNow;
            for (var i = 0; i < 5; i++)
                await SaveAgedAsync(store, root, TimeSpan.FromHours(48), now);

            // Tệp tên lạ và thư mục con không thuộc store: không được đụng tới.
            var foreign = Path.Combine(root, "notes.txt");
            await File.WriteAllTextAsync(foreign, "x");
            File.SetLastWriteTimeUtc(foreign, now - TimeSpan.FromDays(10));
            var subDir = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(subDir);

            var cleaner = NewCleaner(store);
            (await cleaner.CleanAsync(now, maxDeletes: 3)).ShouldBe(3);
            (await cleaner.CleanAsync(now, maxDeletes: 3)).ShouldBe(2);
            (await cleaner.CleanAsync(now, maxDeletes: 3)).ShouldBe(0);

            File.Exists(foreign).ShouldBeTrue();
            Directory.Exists(subDir).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Worker_Config_Defaults_And_Overrides()
    {
        IConfiguration Cfg(params (string, string)[] kv)
        {
            var d = new Dictionary<string, string?>();
            foreach (var (k, v) in kv) d[k] = v;
            return new ConfigurationBuilder().AddInMemoryCollection(d).Build();
        }

        FarmerMediaOrphanCleanupWorker.IsEnabled(Cfg()).ShouldBeTrue();
        FarmerMediaOrphanCleanupWorker.IsEnabled(Cfg((FarmerMediaOrphanCleanupWorker.EnabledConfigKey, "false"))).ShouldBeFalse();
        FarmerMediaOrphanCleanupWorker.ResolveIntervalHours(Cfg()).ShouldBe(24);
        FarmerMediaOrphanCleanupWorker.ResolveIntervalHours(Cfg((FarmerMediaOrphanCleanupWorker.IntervalHoursConfigKey, "6"))).ShouldBe(6);
        FarmerMediaOrphanCleanupWorker.ResolveIntervalHours(Cfg((FarmerMediaOrphanCleanupWorker.IntervalHoursConfigKey, "0"))).ShouldBe(24);
    }
}
