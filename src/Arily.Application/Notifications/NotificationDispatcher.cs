using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Enums;
using Arily.FarmerLinks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.Security.Encryption;

namespace Arily.Notifications;

/// <summary>
/// Xử lý outbox đến hạn của tenant hiện tại (người gọi phải đặt ICurrentTenant và UoW).
/// Không bao giờ ghi SĐT thô hoặc token vào log.
/// </summary>
public class NotificationDispatcher : ITransientDependency
{
    public const int BatchSize = 50;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(2);
    public const string PossiblyDuplicateCode = "POSSIBLY_DUPLICATE";

    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly NotificationOutboxEnqueuer _enqueuer;
    private readonly INotificationSenderResolver _senderResolver;
    private readonly IConsentChecker _consentChecker;
    private readonly IStringEncryptionService _encryption;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly ILogger<NotificationDispatcher> _logger;
    private readonly IConfiguration _configuration;
    private readonly IRepository<FarmerAccessLink, Guid> _linkRepository;

    public NotificationDispatcher(
        IRepository<NotificationOutbox, Guid> outboxRepository,
        NotificationOutboxEnqueuer enqueuer,
        INotificationSenderResolver senderResolver,
        IConsentChecker consentChecker,
        IStringEncryptionService encryption,
        IAsyncQueryableExecuter executer,
        ILogger<NotificationDispatcher> logger,
        IConfiguration configuration,
        IRepository<FarmerAccessLink, Guid> linkRepository)
    {
        _linkRepository = linkRepository;
        _configuration = configuration;
        _outboxRepository = outboxRepository;
        _enqueuer = enqueuer;
        _senderResolver = senderResolver;
        _consentChecker = consentChecker;
        _encryption = encryption;
        _executer = executer;
        _logger = logger;
    }

    /// <summary>Trả số bản ghi đã xử lý (đã giành được).</summary>
    public async Task<int> ProcessDueAsync(DateTime now, CancellationToken ct = default)
    {
        await ReleaseStuckAsync(now);

        var query = await _outboxRepository.GetQueryableAsync();
        var due = await _executer.ToListAsync(
            query.Where(x => x.Status == NotificationStatus.Pending && x.NextAttemptAt <= now)
                 .OrderBy(x => x.NextAttemptAt)
                 .Take(BatchSize));

        var processed = 0;
        foreach (var item in due)
        {
            try
            {
                item.Claim(now, LockDuration);
                await _outboxRepository.UpdateAsync(item, autoSave: true);
            }
            catch (AbpDbConcurrencyException)
            {
                // Worker khác đã giành.
                continue;
            }

            try
            {
                await ProcessOneAsync(item, now, ct);
                processed++;
            }
            catch (Exception ex)
            {
                // Không ghi nội dung (có thể chứa PII); chỉ loại lỗi. Bản ghi sẽ được ReleaseStuck sau LockedUntil.
                _logger.LogError("NotificationDispatcher: lỗi khi xử lý outbox {OutboxId}: {Type}", item.Id, ex.GetType().Name);
            }
        }

        return processed;
    }

    private async Task ReleaseStuckAsync(DateTime now)
    {
        var query = await _outboxRepository.GetQueryableAsync();
        var stuck = await _executer.ToListAsync(
            query.Where(x => x.Status == NotificationStatus.Sending && x.LockedUntil != null && x.LockedUntil < now)
                 .Take(BatchSize));

        foreach (var item in stuck)
        {
            try
            {
                // ReleaseStuck tăng AttemptCount; lần cập nhật này cũng là bước "giành" giữa các worker.
                item.ReleaseStuck(now);
                await _outboxRepository.UpdateAsync(item, autoSave: true);
                await _enqueuer.WriteLogAsync(item, item.AttemptCount, item.Channel, NotificationLogResult.Skipped,
                    NotificationFailureKind.Transient, PossiblyDuplicateCode, "Kẹt ở Sending, có thể đã gửi trùng.", 0);

                if (item.AttemptCount >= item.MaxAttempts)
                    await FailAndFallbackAsync(item, NotificationFailureKind.Transient, "STUCK", countAttempt: false);
            }
            catch (AbpDbConcurrencyException)
            {
            }
        }
    }

    private QuietHoursSettings ReadQuietHours()
    {
        var d = QuietHoursSettings.Default;
        var section = "Notifications:QuietHours:";
        var enabled = bool.TryParse(_configuration[section + "Enabled"], out var e) ? e : d.Enabled;
        var start = int.TryParse(_configuration[section + "StartHour"], out var s) ? s : d.StartHour;
        var end = int.TryParse(_configuration[section + "EndHour"], out var n) ? n : d.EndHour;
        return new QuietHoursSettings(enabled, start, end);
    }

    private async Task ProcessOneAsync(NotificationOutbox outbox, DateTime now, CancellationToken ct)
    {
        // Giờ yên lặng: ZNS/SMS không gửi ban đêm. Dời lịch, không tính là một lần thử. PrintOnly không ảnh hưởng.
        if (outbox.Channel is NotificationChannel.ZaloZns or NotificationChannel.SmsBrandname)
        {
            var quiet = ReadQuietHours();
            if (QuietHours.IsQuiet(now, quiet))
            {
                // Cộng 0–15 phút ngẫu nhiên để các tin không dồn vào đúng EndHour.
                var at = QuietHours.NextAllowedUtc(now, quiet).AddSeconds(Random.Shared.Next(0, 15 * 60 + 1));
                outbox.DeferUntil(at);
                await _outboxRepository.UpdateAsync(outbox, autoSave: true);
                return;
            }
        }

        var attemptNo = outbox.AttemptCount + 1;

        // Kiểm tra lại consent ngay trước khi gửi (rút consent khi đang chờ).
        var consentChannel = NotificationOutboxEnqueuer.ToConsentChannel(outbox.Channel);
        // Tin báo giá kiểm consent PriceAlert theo kênh (không dùng TicketNotification).
        var isPriceAlert = outbox.SubjectType == NotificationOutbox.SubjectPriceAlert;
        var channelPurpose = isPriceAlert ? ConsentPurpose.PriceAlert : ConsentPurpose.TicketNotification;
        var channelConsentLost = consentChannel != null
            && !await _consentChecker.HasConsentAsync(outbox.FarmerId, channelPurpose, consentChannel.Value);
        // Link công nợ cần thêm consent DebtView (kể cả khi đi kênh PrintOnly).
        var debtViewLost = outbox.SubjectType == NotificationOutbox.SubjectDebtLink
            && !await _consentChecker.HasConsentAsync(outbox.FarmerId, ConsentPurpose.DebtView, ConsentChannel.WebLink);
        if (channelConsentLost || debtViewLost)
        {
            outbox.Cancel(NotificationFailureKind.NoConsent, "Nông dân đã rút đồng ý.");
            outbox.ScrubPayload();
            await _outboxRepository.UpdateAsync(outbox, autoSave: true);
            await _enqueuer.WriteLogAsync(outbox, attemptNo, outbox.Channel, NotificationLogResult.Skipped,
                NotificationFailureKind.NoConsent, "NO_CONSENT", null, 0);
            return;
        }

        // Link công nợ: kiểm lại link còn hiệu lực ngay trước khi gửi (có thể hết hạn/bị thu hồi trong lúc chờ).
        if (outbox.SubjectType == NotificationOutbox.SubjectDebtLink)
        {
            var link = await _linkRepository.FindAsync(outbox.SubjectId);
            var reason = link == null ? "LINK_NOT_FOUND"
                : link.IsRevoked ? "LINK_REVOKED"
                : link.IsExpiredAt(now) ? "LINK_EXPIRED"
                : null;
            if (reason != null)
            {
                outbox.Cancel(NotificationFailureKind.Permanent, reason);
                outbox.ScrubPayload();
                await _outboxRepository.UpdateAsync(outbox, autoSave: true);
                await _enqueuer.WriteLogAsync(outbox, attemptNo, outbox.Channel, NotificationLogResult.Skipped,
                    NotificationFailureKind.Permanent, reason, "Link công nợ không còn hiệu lực, huỷ tin.", 0);
                return;
            }
        }

        var sender = _senderResolver.Resolve(outbox.Channel);
        var sw = Stopwatch.StartNew();
        SendResult result;
        if (sender == null)
        {
            result = SendResult.Fail(NotificationFailureKind.Permanent, "NO_SENDER", "Kênh chưa có bộ gửi.");
        }
        else
        {
            try
            {
                var recipient = _encryption.Decrypt(outbox.RecipientEncrypted) ?? string.Empty;
                var parameters = JsonSerializer.Deserialize<Dictionary<string, string>>(outbox.PayloadJson)
                                 ?? new Dictionary<string, string>();
                var message = new NotificationMessage(
                    outbox.Id, recipient, outbox.TemplateCode, outbox.TemplateVersion, parameters, outbox.IdempotencyKey);
                result = await sender.SendAsync(message, ct);
            }
            catch (Exception ex)
            {
                // Sender không được ném lỗi; nếu lỡ ném thì coi là tạm thời.
                _logger.LogError("NotificationDispatcher: sender ném lỗi {Type}", ex.GetType().Name);
                result = SendResult.Fail(NotificationFailureKind.Transient, "SENDER_EXCEPTION", ex.GetType().Name);
            }
        }
        sw.Stop();
        var latency = (int)Math.Min(sw.ElapsedMilliseconds, int.MaxValue);

        if (result.Success)
        {
            outbox.MarkSent(now, result.ProviderMessageId);
            // Link công nợ: token không còn cần nữa, xoá khỏi DB (không thể gửi lại bằng payload này).
            outbox.ScrubPayload();
            await _outboxRepository.UpdateAsync(outbox, autoSave: true);
            await _enqueuer.WriteLogAsync(outbox, attemptNo, outbox.Channel, NotificationLogResult.Success,
                NotificationFailureKind.None, result.ProviderCode, result.ProviderMessage, latency);
            return;
        }

        await _enqueuer.WriteLogAsync(outbox, attemptNo, outbox.Channel, NotificationLogResult.Failed,
            result.Failure, result.ProviderCode, result.ProviderMessage, latency);

        var transient = result.Failure == NotificationFailureKind.Transient;
        if (transient && attemptNo < outbox.MaxAttempts)
        {
            var delay = result.RetryAfter ?? NotificationBackoff.RandomDelay(attemptNo);
            outbox.ScheduleRetry(now.Add(delay), result.Failure, result.ProviderMessage ?? result.ProviderCode);
            await _outboxRepository.UpdateAsync(outbox, autoSave: true);
            return;
        }

        // Lỗi vĩnh viễn hoặc hết lượt: Failed rồi chuyển kênh kế tiếp.
        await FailAndFallbackAsync(outbox, result.Failure, result.ProviderMessage ?? result.ProviderCode, countAttempt: true);
    }

    /// <summary>Hết lượt hoặc lỗi vĩnh viễn: đánh Failed, tạo outbox kênh kế tiếp; không còn kênh thì DeadLetter.</summary>
    private async Task FailAndFallbackAsync(NotificationOutbox outbox, NotificationFailureKind kind, string? error, bool countAttempt)
    {
        outbox.MarkFailed(kind, error, countAttempt, deadLetter: false);
        var setting = await _enqueuer.GetSettingAsync();
        var next = setting == null ? null : await _enqueuer.CreateFallbackAsync(outbox, setting);
        if (next == null)
            outbox.MarkDeadLetter();
        // Bản kế tiếp (nếu có) đã sao chép payload ở trên; bản lỗi này không cần giữ token nữa.
        outbox.ScrubPayload();
        await _outboxRepository.UpdateAsync(outbox, autoSave: true);
    }
}
