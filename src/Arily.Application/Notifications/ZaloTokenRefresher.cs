using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Arily.Notifications;

public enum ZaloRefreshStatus
{
    /// <summary>Tenant không dùng OAuth (token dán tay) hoặc chưa có cấu hình.</summary>
    NotApplicable = 0,

    /// <summary>Đã gọi Zalo và lưu cặp token mới.</summary>
    Refreshed = 1,

    /// <summary>Token đã được làm mới bởi tiến trình khác hoặc chưa cần làm mới: không gọi Zalo.</summary>
    AlreadyFresh = 2,

    /// <summary>Refresh token hỏng/hết hạn: đã đặt NeedsReconnect.</summary>
    NeedsReconnect = 3,

    /// <summary>Lỗi tạm thời (mạng, 5xx, khoá bận, chưa cấu hình OAuth): không đổi trạng thái.</summary>
    Transient = 4
}

/// <summary>Kết quả làm mới. AccessToken là bản rõ, chỉ dùng trong bộ nhớ, không log, không trả ra DTO.</summary>
public sealed class ZaloRefreshResult
{
    public ZaloRefreshStatus Status { get; init; }
    public string? AccessToken { get; init; }
}

/// <summary>
/// Làm mới token Zalo OA của tenant hiện tại. Khoá phân tán theo tenant; token mới xoay vòng được lưu
/// (và commit) trong một UoW riêng TRƯỚC khi nhả khoá, nên tiến trình đến sau thấy token mới và không gọi Zalo lần nữa.
/// </summary>
public class ZaloTokenRefresher : ITransientDependency
{
    public static readonly TimeSpan RefreshWindow = TimeSpan.FromHours(1);
    public static readonly TimeSpan DefaultAccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan DefaultRefreshLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(15);

    private readonly ZaloOAuthClient _client;
    private readonly IRepository<TenantNotificationSetting, Guid> _repository;
    private readonly IStringEncryptionService _encryption;
    private readonly IAbpDistributedLock _lock;
    private readonly IUnitOfWorkManager _uowManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly IClock _clock;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly IConfiguration _configuration;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ILogger<ZaloTokenRefresher> _logger;

    public ZaloTokenRefresher(
        ZaloOAuthClient client,
        IRepository<TenantNotificationSetting, Guid> repository,
        IStringEncryptionService encryption,
        IAbpDistributedLock distributedLock,
        IUnitOfWorkManager uowManager,
        ICurrentTenant currentTenant,
        IClock clock,
        IAsyncQueryableExecuter executer,
        IConfiguration configuration,
        IGuidGenerator guidGenerator,
        ILogger<ZaloTokenRefresher> logger)
    {
        _client = client;
        _repository = repository;
        _encryption = encryption;
        _lock = distributedLock;
        _uowManager = uowManager;
        _currentTenant = currentTenant;
        _clock = clock;
        _executer = executer;
        _configuration = configuration;
        _guidGenerator = guidGenerator;
        _logger = logger;
    }

    /// <summary>Trước khi gửi: làm mới nếu access token còn dưới 1 giờ.</summary>
    public Task<ZaloRefreshResult> RefreshIfExpiringAsync(CancellationToken ct = default)
        => RefreshCoreAsync(rejectedAccessToken: null, ct);

    /// <summary>Sau khi Zalo báo lỗi token: làm mới bất kể hạn, trừ khi token đã bị tiến trình khác thay.</summary>
    public Task<ZaloRefreshResult> RefreshAfterTokenErrorAsync(string rejectedAccessToken, CancellationToken ct = default)
        => RefreshCoreAsync(rejectedAccessToken, ct);

    /// <summary>Dùng cho worker: làm mới tenant hiện tại nếu sắp hết hạn.</summary>
    public Task<ZaloRefreshResult> RefreshDueAsync(CancellationToken ct = default)
        => RefreshCoreAsync(rejectedAccessToken: null, ct);

    private async Task<ZaloRefreshResult> RefreshCoreAsync(string? rejectedAccessToken, CancellationToken ct)
    {
        if (!ZaloOAuthOptions.From(_configuration).IsConfigured)
        {
            _logger.LogWarning("ZaloTokenRefresher: thiếu cấu hình App:ZaloOa, bỏ qua làm mới");
            return new ZaloRefreshResult { Status = ZaloRefreshStatus.Transient };
        }

        var tenantId = _currentTenant.Id;
        await using var handle = await _lock.TryAcquireAsync($"ZaloOaRefresh:{tenantId}", LockTimeout, ct);
        if (handle == null)
            return new ZaloRefreshResult { Status = ZaloRefreshStatus.Transient };

        // UoW riêng: đọc bản mới nhất từ DB và commit xong mới nhả khoá.
        using var uow = _uowManager.Begin(requiresNew: true, isTransactional: true);
        var setting = await FindAsync();
        if (setting == null || !setting.HasZnsRefreshToken)
            return new ZaloRefreshResult { Status = ZaloRefreshStatus.NotApplicable };
        if (setting.ZnsNeedsReconnect)
            return new ZaloRefreshResult { Status = ZaloRefreshStatus.NeedsReconnect };

        var now = _clock.Now;
        var current = _encryption.Decrypt(setting.ZnsAccessTokenEncrypted);
        var stillValid = rejectedAccessToken == null
            ? !setting.ZnsAccessTokenExpiresWithin(now, RefreshWindow)
            : !string.Equals(current, rejectedAccessToken, StringComparison.Ordinal);
        if (stillValid && !string.IsNullOrEmpty(current))
            return new ZaloRefreshResult { Status = ZaloRefreshStatus.AlreadyFresh, AccessToken = current };

        if (setting.ZnsRefreshTokenExpiresAt.HasValue && setting.ZnsRefreshTokenExpiresAt.Value <= now)
            return await MarkNeedsReconnectAsync(setting, uow, "refresh token hết hạn");

        var refreshToken = _encryption.Decrypt(setting.ZnsRefreshTokenEncrypted);
        if (string.IsNullOrEmpty(refreshToken))
            return await MarkNeedsReconnectAsync(setting, uow, "không đọc được refresh token");

        var result = await _client.RefreshAsync(refreshToken, ct);
        if (result.Outcome == ZaloTokenOutcome.Transient)
            return new ZaloRefreshResult { Status = ZaloRefreshStatus.Transient };
        if (result.Outcome == ZaloTokenOutcome.Rejected)
            return await MarkNeedsReconnectAsync(setting, uow, "Zalo từ chối refresh token");

        ApplyTokens(setting, result, now);
        await _repository.UpdateAsync(setting, autoSave: true, cancellationToken: ct);
        await uow.CompleteAsync(ct);
        return new ZaloRefreshResult { Status = ZaloRefreshStatus.Refreshed, AccessToken = result.AccessToken };
    }

    /// <summary>Lưu cặp token sau khi đổi code (callback). Tạo dòng cấu hình nếu tenant chưa có.</summary>
    public async Task StoreExchangedAsync(ZaloTokenResult result, CancellationToken ct = default)
    {
        var tenantId = _currentTenant.Id;
        await using var handle = await _lock.TryAcquireAsync($"ZaloOaRefresh:{tenantId}", LockTimeout, ct);
        using var uow = _uowManager.Begin(requiresNew: true, isTransactional: true);
        var setting = await FindAsync();
        var isNew = setting == null;
        setting ??= new TenantNotificationSetting(_guidGenerator.Create(), tenantId);
        if (isNew)
            setting.Update(TenantNotificationSetting.DefaultChannelsOrder, null, null,
                TenantNotificationSetting.DefaultRetentionMonths, false);

        ApplyTokens(setting, result, _clock.Now);
        if (isNew)
            await _repository.InsertAsync(setting, autoSave: true, cancellationToken: ct);
        else
            await _repository.UpdateAsync(setting, autoSave: true, cancellationToken: ct);
        await uow.CompleteAsync(ct);
    }

    private void ApplyTokens(TenantNotificationSetting setting, ZaloTokenResult result, DateTime now)
    {
        var accessLifetime = result.ExpiresInSeconds is { } a ? TimeSpan.FromSeconds(a) : DefaultAccessLifetime;
        var refreshLifetime = result.RefreshExpiresInSeconds is { } r ? TimeSpan.FromSeconds(r) : DefaultRefreshLifetime;
        if (result.ExpiresInSeconds == null)
            _logger.LogWarning("ZaloTokenRefresher: phản hồi thiếu expires_in, dùng mặc định access 1 giờ");
        if (result.RefreshExpiresInSeconds == null)
            _logger.LogWarning("ZaloTokenRefresher: phản hồi thiếu hạn refresh token, dùng mặc định 30 ngày");

        setting.SetZnsOAuthTokens(
            _encryption.Encrypt(result.AccessToken!)!,
            _encryption.Encrypt(result.RefreshToken!)!,
            now + accessLifetime,
            now + refreshLifetime);
    }

    private async Task<ZaloRefreshResult> MarkNeedsReconnectAsync(TenantNotificationSetting setting, IUnitOfWork uow, string reason)
    {
        _logger.LogWarning("ZaloTokenRefresher: tenant={TenantId} cần kết nối lại Zalo ({Reason})", _currentTenant.Id, reason);
        setting.MarkZnsNeedsReconnect();
        await _repository.UpdateAsync(setting, autoSave: true);
        await uow.CompleteAsync();
        return new ZaloRefreshResult { Status = ZaloRefreshStatus.NeedsReconnect };
    }

    private async Task<TenantNotificationSetting?> FindAsync()
    {
        var query = await _repository.GetQueryableAsync();
        return await _executer.FirstOrDefaultAsync(query);
    }
}
