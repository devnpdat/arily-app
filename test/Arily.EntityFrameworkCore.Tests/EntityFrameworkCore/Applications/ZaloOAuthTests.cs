using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>W-07: Zalo OA OAuth v4. Không gọi mạng thật: mọi request đi qua FakeHandler.</summary>
public class ZaloOAuthTests : ArilyEntityFrameworkCoreTestBase
{
    private sealed record Call(string Url, string? AccessTokenHeader, string? SecretHeader, string Body);

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<Call, HttpResponseMessage> _respond;
        private readonly object _gate = new();
        public List<Call> Calls { get; } = new();

        public FakeHandler(Func<Call, HttpResponseMessage> respond) => _respond = respond;

        public IEnumerable<Call> OAuthCalls => Snapshot().Where(c => c.Url.Contains("oauth.zaloapp.com"));
        public IEnumerable<Call> ZnsCalls => Snapshot().Where(c => !c.Url.Contains("oauth.zaloapp.com"));

        private List<Call> Snapshot()
        {
            lock (_gate) return Calls.ToList();
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            var call = new Call(
                request.RequestUri!.ToString(),
                request.Headers.TryGetValues("access_token", out var a) ? string.Join(",", a) : null,
                request.Headers.TryGetValues("secret_key", out var s) ? string.Join(",", s) : null,
                body);
            lock (_gate) Calls.Add(call);
            return _respond(call);
        }
    }

    private sealed class FakeFactory : IZnsHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public FakeFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient() => new(_handler, disposeHandler: false);
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK)
        => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private const string Secret = "unit-test-secret-key";
    private const string ZnsOk = "{\"error\":0,\"message\":\"Success\",\"data\":{\"msg_id\":\"m-1\"}}";
    private const string ZnsTokenExpired = "{\"error\":-124,\"message\":\"token invalid\"}";
    private const string TokenRejected = "{\"error\":-14014,\"message\":\"invalid refresh token\"}";

    private static string TokensJson(string access, string refresh, string? expiresIn = "3600", string? refreshExpiresIn = null)
    {
        var sb = new StringBuilder("{\"access_token\":\"" + access + "\",\"refresh_token\":\"" + refresh + "\"");
        if (expiresIn != null) sb.Append(",\"expires_in\":\"" + expiresIn + "\"");
        if (refreshExpiresIn != null) sb.Append(",\"refresh_token_expires_in\":\"" + refreshExpiresIn + "\"");
        return sb.Append('}').ToString();
    }

    private static IConfiguration Config(bool oauth = true)
    {
        var values = new Dictionary<string, string?>();
        if (oauth)
        {
            values["App:ZaloOa:AppId"] = "app-1";
            values["App:ZaloOa:SecretKey"] = Secret;
            values["App:ZaloOa:RedirectUri"] = "https://example.test/api/zalo/oauth/callback";
        }
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private sealed class Clock
    {
        public DateTime Now = DateTime.UtcNow;
        public IClock AsClock()
        {
            var c = Substitute.For<IClock>();
            c.Now.Returns(_ => Now);
            return c;
        }
    }

    private ZaloTokenRefresher CreateRefresher(FakeHandler handler, Clock clock, bool oauthConfigured = true)
    {
        var config = Config(oauthConfigured);
        var client = new ZaloOAuthClient(new FakeFactory(handler), config, NullLogger<ZaloOAuthClient>.Instance);
        return new ZaloTokenRefresher(
            client,
            GetRequiredService<IRepository<TenantNotificationSetting, Guid>>(),
            GetRequiredService<IStringEncryptionService>(),
            GetRequiredService<IAbpDistributedLock>(),
            GetRequiredService<IUnitOfWorkManager>(),
            GetRequiredService<ICurrentTenant>(),
            clock.AsClock(),
            GetRequiredService<IAsyncQueryableExecuter>(),
            config,
            GetRequiredService<IGuidGenerator>(),
            NullLogger<ZaloTokenRefresher>.Instance);
    }

    private ZaloZnsSender CreateSender(FakeHandler handler, ZaloTokenRefresher refresher)
        => new(
            new FakeFactory(handler),
            GetRequiredService<IRepository<TenantNotificationSetting, Guid>>(),
            GetRequiredService<IStringEncryptionService>(),
            GetRequiredService<IConfiguration>(),
            GetRequiredService<ICurrentTenant>(),
            GetRequiredService<IAsyncQueryableExecuter>(),
            NullLogger<ZaloZnsSender>.Instance,
            refresher);

    private ZaloOAuthAppService CreateAppService(FakeHandler handler, Clock clock, bool oauthConfigured = true)
    {
        var config = Config(oauthConfigured);
        var service = new ZaloOAuthAppService(
            GetRequiredService<IDistributedCache<ZaloOAuthStateCacheItem>>(),
            config,
            new ZaloOAuthClient(new FakeFactory(handler), config, NullLogger<ZaloOAuthClient>.Instance),
            CreateRefresher(handler, clock, oauthConfigured),
            clock.AsClock())
        {
            LazyServiceProvider = GetRequiredService<IAbpLazyServiceProvider>()
        };
        return service;
    }

    private async Task SeedOAuthSettingAsync(Guid tenantId, string access, string refresh, DateTime accessExpiresAt, DateTime refreshExpiresAt)
    {
        var repo = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        var enc = GetRequiredService<IStringEncryptionService>();
        var currentTenant = GetRequiredService<ICurrentTenant>();
        using (currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var s = new TenantNotificationSetting(Guid.NewGuid(), tenantId);
                s.Update("ZaloZns,PrintOnly", "oa-1", "tpl-1", 12, true);
                s.SetZnsOAuthTokens(enc.Encrypt(access)!, enc.Encrypt(refresh)!, accessExpiresAt, refreshExpiresAt);
                await repo.InsertAsync(s, autoSave: true);
            });
        }
    }

    private async Task<(string? Access, string? Refresh, DateTime? AccessExp, DateTime? RefreshExp, ZnsTokenStatus Status, bool Configured)> ReadAsync(Guid tenantId)
    {
        var repo = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        var enc = GetRequiredService<IStringEncryptionService>();
        var exec = GetRequiredService<IAsyncQueryableExecuter>();
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            return await WithUnitOfWorkAsync(async () =>
            {
                var s = await exec.FirstAsync(await repo.GetQueryableAsync());
                return (enc.Decrypt(s.ZnsAccessTokenEncrypted), enc.Decrypt(s.ZnsRefreshTokenEncrypted),
                    s.ZnsAccessTokenExpiresAt, s.ZnsRefreshTokenExpiresAt, s.ZnsTokenStatus, s.ZnsConfigured);
            });
        }
    }

    private static NotificationMessage Message()
        => new(Guid.NewGuid(), "+84912345678", "WEIGHING_TICKET_V1", 1,
            new Dictionary<string, string> { ["ticket_no"] = "WT-1" }, new string('k', 100));

    private static Dictionary<string, string> Form(string body)
        => body.Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p.Length > 1 ? p[1] : ""));

    private static (string State, string Challenge) ParseConnectUrl(string url)
    {
        var uri = new Uri(url);
        var q = uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        q["app_id"].ShouldBe("app-1");
        q["code_challenge_method"].ShouldBe("S256");
        q["redirect_uri"].ShouldBe("https://example.test/api/zalo/oauth/callback");
        return (q["state"], q["code_challenge"]);
    }

    // ---- Đổi code, PKCE, state ----

    [Fact]
    public async Task Callback_Exchanges_Code_And_Stores_Encrypted_Tokens()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        var handler = new FakeHandler(_ => Json(TokensJson("A1", "R1", "3600", "7776000")));
        var service = CreateAppService(handler, clock);

        string url;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            url = (await service.GetConnectUrlAsync()).Url;
        var (state, challenge) = ParseConnectUrl(url);

        var result = await service.HandleCallbackAsync("the-code", state);
        result.Connected.ShouldBeTrue();

        var call = handler.OAuthCalls.Single();
        call.SecretHeader.ShouldBe(Secret);
        var form = Form(call.Body);
        form["code"].ShouldBe("the-code");
        form["grant_type"].ShouldBe("authorization_code");
        form["app_id"].ShouldBe("app-1");
        // code_verifier gửi lên phải khớp code_challenge (S256) đã đưa vào URL.
        ZaloOAuthAppService.ChallengeOf(form["code_verifier"]).ShouldBe(challenge);

        var stored = await ReadAsync(tenantId);
        stored.Access.ShouldBe("A1");
        stored.Refresh.ShouldBe("R1");
        stored.AccessExp!.Value.ShouldBe(clock.Now.AddSeconds(3600), TimeSpan.FromSeconds(1));
        stored.RefreshExp!.Value.ShouldBe(clock.Now.AddSeconds(7776000), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Callback_Rejects_Unknown_State()
    {
        var handler = new FakeHandler(_ => Json(TokensJson("A1", "R1")));
        var service = CreateAppService(handler, new Clock());

        var ex = await Should.ThrowAsync<BusinessException>(() => service.HandleCallbackAsync("code", "khong-ton-tai"));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);
        handler.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Callback_Rejects_Expired_State()
    {
        var clock = new Clock();
        var handler = new FakeHandler(_ => Json(TokensJson("A1", "R1")));
        var service = CreateAppService(handler, clock);
        var (state, _) = ParseConnectUrl((await service.GetConnectUrlAsync()).Url);

        clock.Now = clock.Now.AddMinutes(10).AddSeconds(1);

        var ex = await Should.ThrowAsync<BusinessException>(() => service.HandleCallbackAsync("code", state));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);
        handler.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Callback_State_Is_Single_Use()
    {
        var handler = new FakeHandler(_ => Json(TokensJson("A1", "R1")));
        var service = CreateAppService(handler, new Clock());
        string url;
        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
            url = (await service.GetConnectUrlAsync()).Url;
        var (state, _) = ParseConnectUrl(url);

        (await service.HandleCallbackAsync("code", state)).Connected.ShouldBeTrue();

        var ex = await Should.ThrowAsync<BusinessException>(() => service.HandleCallbackAsync("code", state));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);
        handler.OAuthCalls.Count().ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_Callbacks_Same_State_Only_First_Succeeds()
    {
        var handler = new FakeHandler(_ => Json(TokensJson("A1", "R1")));
        var service = CreateAppService(handler, new Clock());
        string url;
        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
            url = (await service.GetConnectUrlAsync()).Url;
        var (state, _) = ParseConnectUrl(url);

        async Task<bool> Run()
        {
            try
            {
                return (await service.HandleCallbackAsync("code", state)).Connected;
            }
            catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.ZaloOAuthStateInvalid)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(Run)));

        results.Count(r => r).ShouldBe(1);
        handler.OAuthCalls.Count().ShouldBe(1);
    }

    [Fact]
    public async Task OAuth_Without_Config_Reports_Clear_Error_And_Manual_Token_Still_Works()
    {
        var service = CreateAppService(new FakeHandler(_ => Json("{}")), new Clock(), oauthConfigured: false);
        var ex = await Should.ThrowAsync<BusinessException>(() => service.GetConnectUrlAsync());
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ZaloOAuthNotConfigured);

        // Dán token tay vẫn dùng được khi không có cấu hình OAuth.
        var enc = GetRequiredService<IStringEncryptionService>();
        var setting = new TenantNotificationSetting(Guid.NewGuid(), null);
        setting.Update("ZaloZns,PrintOnly", "oa-1", "tpl-1", 12, true);
        setting.SetManualZnsAccessTokenEncrypted(enc.Encrypt("manual-token")!);
        setting.ZnsConfigured.ShouldBeTrue();
        setting.HasZnsRefreshToken.ShouldBeFalse();
    }

    // ---- Refresh ----

    [Fact]
    public async Task Refresh_Rotates_Refresh_Token_And_Saves_New_Pair()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddMinutes(10), clock.Now.AddDays(10));
        var handler = new FakeHandler(_ => Json(TokensJson("A2", "R2", "7200")));
        var refresher = CreateRefresher(handler, clock);

        ZaloRefreshResult result;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            result = await refresher.RefreshIfExpiringAsync();

        result.Status.ShouldBe(ZaloRefreshStatus.Refreshed);
        result.AccessToken.ShouldBe("A2");
        var form = Form(handler.OAuthCalls.Single().Body);
        form["grant_type"].ShouldBe("refresh_token");
        form["refresh_token"].ShouldBe("R1");

        var stored = await ReadAsync(tenantId);
        stored.Access.ShouldBe("A2");
        stored.Refresh.ShouldBe("R2");
        stored.AccessExp!.Value.ShouldBe(clock.Now.AddSeconds(7200), TimeSpan.FromSeconds(1));
        stored.Status.ShouldBe(ZnsTokenStatus.Ok);
    }

    [Fact]
    public async Task Refresh_Uses_Defaults_When_Expires_In_Missing()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddMinutes(5), clock.Now.AddDays(10));
        var handler = new FakeHandler(_ => Json(TokensJson("A2", "R2", expiresIn: null)));

        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            (await CreateRefresher(handler, clock).RefreshIfExpiringAsync()).Status.ShouldBe(ZaloRefreshStatus.Refreshed);

        var stored = await ReadAsync(tenantId);
        stored.AccessExp!.Value.ShouldBe(clock.Now.AddHours(1), TimeSpan.FromSeconds(1));
        stored.RefreshExp!.Value.ShouldBe(clock.Now.AddDays(30), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Refresh_Skips_Zalo_When_Token_Is_Still_Fresh()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddHours(5), clock.Now.AddDays(10));
        var handler = new FakeHandler(_ => Json(TokensJson("A2", "R2")));

        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            var result = await CreateRefresher(handler, clock).RefreshIfExpiringAsync();
            result.Status.ShouldBe(ZaloRefreshStatus.AlreadyFresh);
            result.AccessToken.ShouldBe("A1");
        }
        handler.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Concurrent_Refresh_Calls_Zalo_Once()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddMinutes(10), clock.Now.AddDays(10));
        var handler = new FakeHandler(_ =>
        {
            Thread.Sleep(100); // giữ khoá đủ lâu để lần gọi thứ hai phải chờ
            return Json(TokensJson("A2", "R2", "7200"));
        });
        var refresher = CreateRefresher(handler, clock);

        ZaloRefreshResult[] results;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            results = await Task.WhenAll(
                Task.Run(() => refresher.RefreshIfExpiringAsync()),
                Task.Run(() => refresher.RefreshIfExpiringAsync()),
                Task.Run(() => refresher.RefreshIfExpiringAsync()));
        }

        handler.OAuthCalls.Count().ShouldBe(1);
        results.Select(r => r.AccessToken).ShouldAllBe(t => t == "A2");
        (await ReadAsync(tenantId)).Refresh.ShouldBe("R2");
    }

    // ---- Sender: retry và NeedsReconnect ----

    [Fact]
    public async Task Sender_Refreshes_Before_Send_When_Token_Expires_Soon()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddMinutes(10), clock.Now.AddDays(10));
        var handler = new FakeHandler(c => c.Url.Contains("oauth.zaloapp.com") ? Json(TokensJson("A2", "R2")) : Json(ZnsOk));
        var sender = CreateSender(handler, CreateRefresher(handler, clock));

        SendResult result;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            result = await WithUnitOfWorkAsync(() => sender.SendAsync(Message()));

        result.Success.ShouldBeTrue();
        handler.ZnsCalls.Single().AccessTokenHeader.ShouldBe("A2");
    }

    [Fact]
    public async Task Sender_Token_Error_Refreshes_Once_And_Retries_Once()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddHours(5), clock.Now.AddDays(10));
        var handler = new FakeHandler(c =>
        {
            if (c.Url.Contains("oauth.zaloapp.com")) return Json(TokensJson("A2", "R2"));
            return c.AccessTokenHeader == "A1" ? Json(ZnsTokenExpired) : Json(ZnsOk);
        });
        var sender = CreateSender(handler, CreateRefresher(handler, clock));

        SendResult result;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            result = await WithUnitOfWorkAsync(() => sender.SendAsync(Message()));

        result.Success.ShouldBeTrue();
        handler.OAuthCalls.Count().ShouldBe(1);
        handler.ZnsCalls.Select(c => c.AccessTokenHeader).ToArray().ShouldBe(new[] { "A1", "A2" });
    }

    [Fact]
    public async Task Sender_Failed_Refresh_Sets_NeedsReconnect_And_Zns_Becomes_Unavailable()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "A1", "R1", clock.Now.AddHours(5), clock.Now.AddDays(10));
        var handler = new FakeHandler(c => c.Url.Contains("oauth.zaloapp.com") ? Json(TokenRejected) : Json(ZnsTokenExpired));
        var sender = CreateSender(handler, CreateRefresher(handler, clock));

        SendResult result;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
            result = await WithUnitOfWorkAsync(() => sender.SendAsync(Message()));

        result.Success.ShouldBeFalse();
        result.ProviderCode.ShouldBe("NEEDS_RECONNECT");
        handler.ZnsCalls.Count().ShouldBe(1); // không gửi lại khi refresh hỏng

        (await ReadAsync(tenantId)).Status.ShouldBe(ZnsTokenStatus.NeedsReconnect);
        // Kênh ZNS không khả dụng nên outbox rơi về kênh dự phòng (PrintOnly).
        (await WithUnitOfWorkAsync(() => sender.IsAvailableAsync(tenantId))).ShouldBeFalse();
    }

    // ---- DTO ----

    [Fact]
    public async Task Settings_Dto_Shows_Reconnect_Status_And_Never_Contains_Tokens()
    {
        var tenantId = Guid.NewGuid();
        var clock = new Clock();
        await SeedOAuthSettingAsync(tenantId, "ACCESS-SECRET-VALUE", "REFRESH-SECRET-VALUE", clock.Now.AddHours(5), clock.Now.AddDays(10));

        var appService = GetRequiredService<INotificationSettingAppService>();
        string json;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            var dto = await WithUnitOfWorkAsync(() => appService.GetAsync());
            dto.ZnsConnectedViaOAuth.ShouldBeTrue();
            dto.ZnsNeedsReconnect.ShouldBeFalse();
            json = JsonSerializer.Serialize(dto);
        }
        json.ShouldNotContain("ACCESS-SECRET-VALUE");
        json.ShouldNotContain("REFRESH-SECRET-VALUE");

        // Đánh dấu cần kết nối lại rồi đọc lại DTO.
        var handler = new FakeHandler(_ => Json(TokenRejected));
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            var seed = await SeedExpiredAsync(tenantId, clock, handler);
            seed.ShouldBe(ZaloRefreshStatus.NeedsReconnect);
            var dto = await WithUnitOfWorkAsync(() => appService.GetAsync());
            dto.ZnsNeedsReconnect.ShouldBeTrue();
            dto.ZnsTokenStatus.ShouldBe(ZnsTokenStatus.NeedsReconnect);
            JsonSerializer.Serialize(dto).ShouldNotContain("SECRET-VALUE");
        }
    }

    private async Task<ZaloRefreshStatus> SeedExpiredAsync(Guid tenantId, Clock clock, FakeHandler handler)
    {
        // Ép token hết hạn bằng cách tiến đồng hồ qua hạn access token (5 giờ).
        clock.Now = clock.Now.AddHours(5);
        return (await CreateRefresher(handler, clock).RefreshIfExpiringAsync()).Status;
    }
}
