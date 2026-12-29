using System;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Redis;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;

namespace Arily.Consents;

/// <summary>
/// Cache HasConsent trên Redis, TTL 60 giây. Redis lỗi thì coi như cache miss / bỏ qua, không ném lỗi (đọc DB).
/// Chỉ ghi log loại lỗi, không ghi key (key không có dữ liệu cá nhân nhưng vẫn gọn log).
/// </summary>
public class RedisConsentCache : IConsentCache, ITransientDependency
{
    private readonly IRedisService _redis;
    private readonly ILogger<RedisConsentCache> _logger;

    public RedisConsentCache(IRedisService redis, ILogger<RedisConsentCache> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task<bool?> TryGetAsync(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
    {
        try
        {
            var item = await _redis.StringGetAsync<ConsentCacheItem>(Key(tenantId, farmerId, purpose, channel));
            return item?.Value;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Consent cache read failed, falling back to DB");
            return null;
        }
    }

    public async Task SetAsync(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel, bool hasConsent)
    {
        try
        {
            await _redis.StringSetAsync(
                Key(tenantId, farmerId, purpose, channel), new ConsentCacheItem { Value = hasConsent }, RedisTtl.Consent);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Consent cache write failed");
        }
    }

    public async Task InvalidateAsync(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
    {
        try
        {
            await _redis.KeyDeleteAsync(Key(tenantId, farmerId, purpose, channel));
        }
        catch (Exception ex)
        {
            // Hết TTL 60 giây thì tự đúng lại; ghi cảnh báo để theo dõi.
            _logger.LogWarning(ex, "Consent cache invalidate failed");
        }
    }

    private static string Key(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
        => RedisKeys.Consent(tenantId, farmerId, (int)purpose, (int)channel);

    public class ConsentCacheItem
    {
        public bool Value { get; set; }
    }
}
