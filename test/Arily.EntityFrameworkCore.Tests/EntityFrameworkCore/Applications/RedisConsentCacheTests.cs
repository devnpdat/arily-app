using System;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Enums;
using Arily.Redis;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class RedisConsentCacheTests : ArilyEntityFrameworkCoreTestBase
{
    private static RedisConsentCache CreateBrokenCache()
    {
        var redis = Substitute.For<IRedisService>();
        redis.StringGetAsync<RedisConsentCache.ConsentCacheItem>(Arg.Any<string>())
            .ThrowsAsync(new InvalidOperationException("redis down"));
        redis.StringSetAsync(Arg.Any<string>(), Arg.Any<RedisConsentCache.ConsentCacheItem>(), Arg.Any<TimeSpan>())
            .ThrowsAsync(new InvalidOperationException("redis down"));
        redis.KeyDeleteAsync(Arg.Any<string>())
            .ThrowsAsync(new InvalidOperationException("redis down"));
        return new RedisConsentCache(redis, NullLogger<RedisConsentCache>.Instance);
    }

    [Fact]
    public async Task Redis_Failure_Does_Not_Throw_And_Get_Returns_Null()
    {
        var cache = CreateBrokenCache();
        var farmerId = Guid.NewGuid();

        (await cache.TryGetAsync(null, farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns)).ShouldBeNull();
        await Should.NotThrowAsync(() => cache.SetAsync(null, farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns, true));
        await Should.NotThrowAsync(() => cache.InvalidateAsync(null, farmerId, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns));
    }

    [Fact]
    public async Task Checker_Reads_Db_When_Redis_Is_Down()
    {
        var tenantId = Guid.NewGuid();
        var currentTenant = GetRequiredService<ICurrentTenant>();
        using (currentTenant.Change(tenantId))
        {
            var policyApp = GetRequiredService<IPrivacyPolicyAppService>();
            var policy = await policyApp.CreateAsync(new CreatePrivacyPolicyVersionInput { Title = "v1", ContentText = "noi dung" });
            await policyApp.ActivateAsync(policy.Id);

            var farmer = new Arily.Crm.Farmer(Guid.NewGuid(), tenantId, "F-R1", "Nong dan R1", "0901000099");
            await WithUnitOfWorkAsync(() => GetRequiredService<IRepository<Arily.Crm.Farmer, Guid>>().InsertAsync(farmer));
            await GetRequiredService<IConsentAppService>().GrantAsync(farmer.Id, new GrantConsentInput
            {
                Purpose = ConsentPurpose.TicketNotification,
                Channel = ConsentChannel.ZaloZns,
                CollectedVia = ConsentCollectedVia.InApp,
                ClientRequestId = Guid.NewGuid()
            });

            var checker = new ConsentChecker(
                GetRequiredService<IRepository<ConsentRecord, Guid>>(),
                CreateBrokenCache(),
                GetRequiredService<IAsyncQueryableExecuter>(),
                currentTenant,
                GetRequiredService<IClock>());

            (await WithUnitOfWorkAsync(() => checker.HasConsentAsync(farmer.Id, ConsentPurpose.TicketNotification, ConsentChannel.ZaloZns))).ShouldBeTrue();
            (await WithUnitOfWorkAsync(() => checker.HasConsentAsync(farmer.Id, ConsentPurpose.Marketing, ConsentChannel.ZaloZns))).ShouldBeFalse();
        }
    }
}
