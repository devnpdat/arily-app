using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Caching;
using Volo.Abp.DistributedLocking;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;

namespace Arily.Notifications;

/// <summary>
/// Dữ liệu PKCE gắn với state. Không chứa token. Bỏ tiền tố tenant của khoá cache vì callback không đăng nhập,
/// không biết tenant trước khi tra state.
/// </summary>
[IgnoreMultiTenancy]
public class ZaloOAuthStateCacheItem
{
    public Guid? TenantId { get; set; }
    public string CodeVerifier { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
}

[RemoteService(IsEnabled = false)]
public class ZaloOAuthAppService : ArilyAppService, IZaloOAuthAppService
{
    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan StateLockTimeout = TimeSpan.FromSeconds(5);

    private readonly IDistributedCache<ZaloOAuthStateCacheItem> _cache;
    private readonly IConfiguration _configuration;
    private readonly ZaloOAuthClient _client;
    private readonly ZaloTokenRefresher _refresher;
    private readonly IClock _clock;

    public ZaloOAuthAppService(
        IDistributedCache<ZaloOAuthStateCacheItem> cache,
        IConfiguration configuration,
        ZaloOAuthClient client,
        ZaloTokenRefresher refresher,
        IClock clock)
    {
        _cache = cache;
        _configuration = configuration;
        _client = client;
        _refresher = refresher;
        _clock = clock;
    }

    [Authorize(ArilyPermissions.Notifications.Settings)]
    public async Task<ZaloConnectUrlDto> GetConnectUrlAsync()
    {
        var options = ZaloOAuthOptions.From(_configuration);
        if (!options.IsConfigured)
            throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthNotConfigured);

        var state = RandomToken(32);
        var verifier = RandomToken(48);
        await _cache.SetAsync(state, new ZaloOAuthStateCacheItem
        {
            TenantId = CurrentTenant.Id,
            CodeVerifier = verifier,
            ExpiresAt = _clock.Now.Add(StateLifetime)
        }, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = StateLifetime });

        var query = new List<KeyValuePair<string, string>>
        {
            new(ZaloOAuthParams.AppId, options.AppId!),
            new(ZaloOAuthParams.RedirectUri, options.RedirectUri!),
            new(ZaloOAuthParams.CodeChallenge, ChallengeOf(verifier)),
            new(ZaloOAuthParams.CodeChallengeMethod, ZaloOAuthParams.CodeChallengeMethodValue),
            new(ZaloOAuthParams.State, state)
        };
        var joined = string.Join("&", query.ConvertAll(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
        var url = options.AuthorizeUrl + (options.AuthorizeUrl.Contains('?') ? "&" : "?") + joined;
        return new ZaloConnectUrlDto { Url = url };
    }

    [AllowAnonymous]
    public async Task<ZaloOAuthCallbackResultDto> HandleCallbackAsync(string? code, string? state)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);

        // State dùng 1 lần: đọc và xoá trong khoá theo state (2 callback song song cùng state chỉ 1 lần lấy được),
        // xoá ngay khi đọc, kể cả khi bước sau lỗi. Khoá dùng hash để key không chứa state.
        var distributedLock = LazyServiceProvider.LazyGetRequiredService<IAbpDistributedLock>();
        var lockKey = "ZaloOAuthState:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
        ZaloOAuthStateCacheItem? item;
        await using (var handle = await distributedLock.TryAcquireAsync(lockKey, StateLockTimeout))
        {
            if (handle == null)
                throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);

            item = await _cache.GetAsync(state);
            if (item == null)
                throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);
            await _cache.RemoveAsync(state);
        }

        if (item.ExpiresAt <= _clock.Now)
            throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthStateInvalid);

        if (!ZaloOAuthOptions.From(_configuration).IsConfigured)
            throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthNotConfigured);

        using (CurrentTenant.Change(item.TenantId))
        {
            var result = await _client.ExchangeCodeAsync(code.Trim(), item.CodeVerifier);
            if (result.Outcome != ZaloTokenOutcome.Success)
                throw new BusinessException(ArilyDomainErrorCodes.ZaloOAuthExchangeFailed);

            await _refresher.StoreExchangedAsync(result);
        }

        return new ZaloOAuthCallbackResultDto { Connected = true };
    }

    private static string Base64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string RandomToken(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    public static string ChallengeOf(string verifier)
        => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
}
