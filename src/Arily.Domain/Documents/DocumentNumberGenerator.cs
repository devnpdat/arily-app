using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DistributedLocking;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Arily.Documents;

/// <summary>
/// Sinh mã chứng từ dạng <c>prefix + yyMMdd + "-" + 4 số tăng dần trong ngày</c> (ngày theo giờ VN).
/// Không cần bảng đếm riêng: dùng <c>existsAsync</c> để dò số nhỏ nhất còn trống trong ngày.
/// </summary>
public class DocumentNumberGenerator : ITransientDependency
{
    /// <summary>Số lần thử tuần tự sau khi dò, trước khi thêm hậu tố ngẫu nhiên.</summary>
    public const int MaxCollisionRetries = 20;

    private const int MaxSequence = 9999;

    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly IClock _clock;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly IUnitOfWorkManager _uowManager;
    private readonly ICurrentTenant _currentTenant;

    /// <summary>Property injection theo kiểu ABP; mặc định NullLogger.</summary>
    public ILogger<DocumentNumberGenerator> Logger { get; set; } = NullLogger<DocumentNumberGenerator>.Instance;

    public DocumentNumberGenerator(
        IClock clock,
        IAbpDistributedLock distributedLock,
        IUnitOfWorkManager uowManager,
        ICurrentTenant currentTenant)
    {
        _clock = clock;
        _distributedLock = distributedLock;
        _uowManager = uowManager;
        _currentTenant = currentTenant;
    }

    /// <summary>
    /// Sinh mã tiếp theo. Khoá phân tán theo (tenant, tiền tố, ngày VN) được giữ đến khi UoW hiện tại dispose
    /// (sau commit/rollback), nên request song song đợi bản ghi của request trước đã commit rồi mới dò số,
    /// không thể cùng ra một mã. Không có UoW: khoá nhả ngay khi sinh xong.
    /// </summary>
    public async Task<string> NextAsync(string prefix, Func<string, Task<bool>> existsAsync)
    {
        var day = GetVietnamNow().ToString("yyMMdd");
        var head = prefix + day + "-";

        await using var scoped = await AcquireScopedAsync($"DocNo:{_currentTenant.Id}:{head}");
        return await NextCoreAsync(head, existsAsync);
    }

    private async Task<IAsyncDisposable> AcquireScopedAsync(string key)
    {
        var uow = _uowManager.Current;
        if (uow != null && uow.Items.ContainsKey(key))
            return NoopDisposable.Instance; // cùng UoW đã giữ khoá (reentrant)

        var handle = await _distributedLock.TryAcquireAsync(key, LockTimeout);
        if (handle == null)
            throw new BusinessException(ArilyDomainErrorCodes.DocumentNumberBusy);

        if (uow == null)
            return handle;

        uow.Items[key] = handle;
        uow.Disposed += (_, _) =>
        {
            // Event đồng bộ; lỗi nhả khoá chỉ ghi log (khoá tự hết hạn), không ném ra khỏi dispose UoW.
            try
            {
                handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Release lock {LockKey} failed", key);
            }
        };
        return NoopDisposable.Instance;
    }

    private sealed class NoopDisposable : IAsyncDisposable
    {
        public static readonly NoopDisposable Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private async Task<string> NextCoreAsync(string head, Func<string, Task<bool>> existsAsync)
    {

        // Dò số nhỏ nhất chưa dùng bằng galloping + chia đôi (giả định các số trong ngày liên tục).
        // Nếu không liên tục thì vòng thử lại bên dưới vẫn bảo đảm không trả mã trùng.
        var seq = await FindFirstFreeAsync(head, existsAsync);

        for (var attempt = 0; attempt < MaxCollisionRetries && seq <= MaxSequence; attempt++, seq++)
        {
            var candidate = head + seq.ToString("D4");
            if (!await existsAsync(candidate))
                return candidate;
        }

        // Hết số trong ngày hoặc trùng liên tục (tạo song song): thêm hậu tố ngẫu nhiên.
        for (var attempt = 0; attempt < MaxCollisionRetries; attempt++)
        {
            var candidate = head + Math.Min(seq, MaxSequence).ToString("D4") + "-" + RandomSuffix();
            if (!await existsAsync(candidate))
                return candidate;
        }

        return head + Math.Min(seq, MaxSequence).ToString("D4") + "-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    }

    private static async Task<int> FindFirstFreeAsync(string head, Func<string, Task<bool>> existsAsync)
    {
        if (!await existsAsync(head + 1.ToString("D4")))
            return 1;

        // Số lo đã tồn tại, số hi chưa tồn tại (hoặc chạm trần).
        var lo = 1;
        var hi = 2;
        while (hi <= MaxSequence && await existsAsync(head + hi.ToString("D4")))
        {
            lo = hi;
            hi = Math.Min(hi * 2, MaxSequence + 1);
        }

        if (hi > MaxSequence)
            return MaxSequence + 1;

        while (hi - lo > 1)
        {
            var mid = lo + (hi - lo) / 2;
            if (await existsAsync(head + mid.ToString("D4")))
                lo = mid;
            else
                hi = mid;
        }

        return hi;
    }

    private DateTime GetVietnamNow()
    {
        var utc = _clock.Now.ToUniversalTime();
        try
        {
            var zone = FindVietnamZone();
            if (zone != null)
                return TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        }
        catch (Exception)
        {
            // rơi xuống +7 cố định
        }

        return utc + VietnamOffset;
    }

    private static TimeZoneInfo? FindVietnamZone()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return null;
    }

    /// <summary>Hậu tố 4 ký tự hex (65 536 giá trị). 0xFFFF là giá trị lớn nhất nên "X4" luôn ra đúng 4 ký tự.</summary>
    internal static string RandomSuffix() => Random.Shared.Next(0, 0x10000).ToString("X4");
}
