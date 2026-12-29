using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Privacy;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Encryption;
using Volo.Abp.Timing;

namespace Arily.Notifications;

/// <summary>
/// Xếp thông báo vào outbox trong cùng UoW với nghiệp vụ gốc. Không gọi mạng.
/// Chọn kênh đầu tiên trong thứ tự của tenant mà nông dân có consent và SĐT hợp lệ; không có thì xếp PrintOnly.
/// </summary>
public class NotificationOutboxEnqueuer : ITransientDependency
{
    private readonly IRepository<TenantNotificationSetting, Guid> _settingRepository;
    private readonly IRepository<NotificationOutbox, Guid> _outboxRepository;
    private readonly IRepository<NotificationLog, Guid> _logRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IConsentChecker _consentChecker;
    private readonly INotificationSenderResolver _senderResolver;
    private readonly IStringEncryptionService _encryption;
    private readonly IPiiHasher _hasher;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ICurrentTenant _currentTenant;
    private readonly IClock _clock;

    public NotificationOutboxEnqueuer(
        IRepository<TenantNotificationSetting, Guid> settingRepository,
        IRepository<NotificationOutbox, Guid> outboxRepository,
        IRepository<NotificationLog, Guid> logRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<Product, Guid> productRepository,
        IConsentChecker consentChecker,
        INotificationSenderResolver senderResolver,
        IStringEncryptionService encryption,
        IPiiHasher hasher,
        IAsyncQueryableExecuter executer,
        IGuidGenerator guidGenerator,
        ICurrentTenant currentTenant,
        IClock clock)
    {
        _settingRepository = settingRepository;
        _outboxRepository = outboxRepository;
        _logRepository = logRepository;
        _orderRepository = orderRepository;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _consentChecker = consentChecker;
        _senderResolver = senderResolver;
        _encryption = encryption;
        _hasher = hasher;
        _executer = executer;
        _guidGenerator = guidGenerator;
        _currentTenant = currentTenant;
        _clock = clock;
    }

    public static string BuildIdempotencyKey(Guid? tenantId, Guid subjectId, NotificationChannel channel, string suffix = "0")
        => $"{tenantId}:{subjectId}:{channel}:{NotificationOutbox.TemplateWeighingTicketV1}:{suffix}";

    public static ConsentChannel? ToConsentChannel(NotificationChannel channel) => channel switch
    {
        NotificationChannel.ZaloZns => ConsentChannel.ZaloZns,
        NotificationChannel.SmsBrandname => ConsentChannel.SmsBrandname,
        _ => null
    };

    public async Task<TenantNotificationSetting?> GetSettingAsync()
    {
        var query = await _settingRepository.GetQueryableAsync();
        return await _executer.FirstOrDefaultAsync(query);
    }

    /// <summary>Trả outbox vừa tạo, hoặc null nếu tenant không bật, hoặc đã có (idempotent).</summary>
    public async Task<NotificationOutbox?> EnqueueWeighingTicketAsync(WeighingTicket ticket)
    {
        var setting = await GetSettingAsync();
        if (setting == null || !setting.IsEnabled)
            return null;

        var order = await _orderRepository.GetAsync(ticket.PurchaseOrderId);
        var farmer = await _farmerRepository.GetAsync(order.FarmerId);
        var product = await _productRepository.FindAsync(order.ProductId);

        // Đơn giá <= 0 nghĩa là chưa chốt giá: không hiện "0đ" cho nông dân.
        var priceSet = order.UnitPrice > 0;
        var model = new WeighingTicketMessageModel(
            ticket.TicketNo,
            product?.Name ?? string.Empty,
            ticket.GrossWeightKg,
            ticket.TareWeightKg,
            ticket.NetWeightKg,
            ticket.PayableWeightKg,
            priceSet ? order.UnitPrice : null,
            priceSet ? VndMoney.Round(ticket.PayableWeightKg * order.UnitPrice) : null,
            ticket.WeighedAt,
            string.IsNullOrWhiteSpace(_currentTenant.Name) ? "Thương lái" : _currentTenant.Name!,
            null);
        var payloadJson = JsonSerializer.Serialize(TemplateRenderer.BuildZnsParams(model));

        var phoneValid = PhoneNumberNormalizer.TryNormalize(farmer.PhoneNumber, out var e164);
        var recipient = phoneValid ? e164 : (farmer.PhoneNumber ?? string.Empty);

        var skipped = new List<(NotificationChannel Channel, NotificationFailureKind Kind, string Code)>();
        var chosen = NotificationChannel.PrintOnly;

        if (!phoneValid)
        {
            skipped.Add((NotificationChannel.PrintOnly, NotificationFailureKind.InvalidRecipient, "INVALID_PHONE"));
        }
        else
        {
            foreach (var channel in setting.GetChannels())
            {
                if (channel == NotificationChannel.PrintOnly)
                    break;

                var sender = _senderResolver.Resolve(channel);
                if (sender == null || !await sender.IsAvailableAsync(_currentTenant.Id))
                {
                    skipped.Add((channel, NotificationFailureKind.Permanent, "CHANNEL_UNAVAILABLE"));
                    continue;
                }

                var consentChannel = ToConsentChannel(channel)!.Value;
                if (!await _consentChecker.HasConsentAsync(farmer.Id, ConsentPurpose.TicketNotification, consentChannel))
                {
                    skipped.Add((channel, NotificationFailureKind.NoConsent, "NO_CONSENT"));
                    continue;
                }

                chosen = channel;
                break;
            }
        }

        var key = BuildIdempotencyKey(_currentTenant.Id, ticket.Id, chosen);
        if (await ExistsAsync(key))
            return null;

        var outbox = NotificationOutbox.Create(
            _guidGenerator.Create(),
            _currentTenant.Id,
            _guidGenerator.Create(),
            key,
            chosen,
            NotificationOutbox.TemplateWeighingTicketV1,
            1,
            NotificationOutbox.SubjectWeighingTicket,
            ticket.Id,
            farmer.Id,
            _encryption.Encrypt(string.IsNullOrEmpty(recipient) ? "-" : recipient) ?? string.Empty,
            _hasher.Hash(recipient),
            PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            payloadJson,
            chosen == NotificationChannel.PrintOnly ? 1 : NotificationBackoff.DefaultMaxAttempts,
            _clock.Now);

        await _outboxRepository.InsertAsync(outbox);

        foreach (var s in skipped)
        {
            await WriteLogAsync(outbox, 0, s.Channel, NotificationLogResult.Skipped, s.Kind, s.Code, null, 0);
        }

        return outbox;
    }

    /// <summary>
    /// Tạo outbox cho kênh kế tiếp (sau kênh của outbox lỗi) cùng CorrelationId. Kênh cần consent và sender khả dụng;
    /// PrintOnly không cần. Trả null nếu hết kênh.
    /// </summary>
    public async Task<NotificationOutbox?> CreateFallbackAsync(NotificationOutbox failed, TenantNotificationSetting setting)
    {
        var channels = setting.GetChannels().ToList();
        // Kênh đã đi qua (kể cả kênh vừa lỗi) thì bỏ; PrintOnly luôn là điểm cuối nếu có trong danh sách.
        var index = channels.IndexOf(failed.Channel);
        var remaining = index >= 0 ? channels.Skip(index + 1) : channels.Where(c => c > failed.Channel);

        foreach (var channel in remaining)
        {
            if (channel != NotificationChannel.PrintOnly)
            {
                var sender = _senderResolver.Resolve(channel);
                if (sender == null || !await sender.IsAvailableAsync(failed.TenantId))
                    continue;

                var consentChannel = ToConsentChannel(channel)!.Value;
                if (!await _consentChecker.HasConsentAsync(failed.FarmerId, ConsentPurpose.TicketNotification, consentChannel))
                    continue;
            }

            var key = BuildIdempotencyKey(failed.TenantId, failed.SubjectId, channel);
            if (await ExistsAsync(key))
                continue;

            var next = NotificationOutbox.Create(
                _guidGenerator.Create(),
                failed.TenantId,
                failed.CorrelationId,
                key,
                channel,
                failed.TemplateCode,
                failed.TemplateVersion,
                failed.SubjectType,
                failed.SubjectId,
                failed.FarmerId,
                failed.RecipientEncrypted,
                failed.RecipientHash,
                failed.RecipientMasked,
                failed.PayloadJson,
                channel == NotificationChannel.PrintOnly ? 1 : NotificationBackoff.DefaultMaxAttempts,
                _clock.Now);
            await _outboxRepository.InsertAsync(next);
            return next;
        }

        return null;
    }

    /// <summary>Gửi lại thủ công: bản sao của outbox cũ, cùng kênh, khoá idempotency có hậu tố ":manual:{n}".</summary>
    public async Task<NotificationOutbox> CreateResendAsync(NotificationOutbox source, int n)
    {
        var key = BuildIdempotencyKey(source.TenantId, source.SubjectId, source.Channel, $"manual:{n}");
        var next = NotificationOutbox.Create(
            _guidGenerator.Create(),
            source.TenantId,
            source.CorrelationId,
            key,
            source.Channel,
            source.TemplateCode,
            source.TemplateVersion,
            source.SubjectType,
            source.SubjectId,
            source.FarmerId,
            source.RecipientEncrypted,
            source.RecipientHash,
            source.RecipientMasked,
            source.PayloadJson,
            source.Channel == NotificationChannel.PrintOnly ? 1 : NotificationBackoff.DefaultMaxAttempts,
            _clock.Now);
        await _outboxRepository.InsertAsync(next);
        return next;
    }

    public async Task WriteLogAsync(
        NotificationOutbox outbox,
        int attemptNo,
        NotificationChannel channel,
        NotificationLogResult result,
        NotificationFailureKind kind,
        string? providerCode,
        string? providerMessage,
        int latencyMs)
    {
        await _logRepository.InsertAsync(new NotificationLog(
            _guidGenerator.Create(),
            outbox.TenantId,
            outbox.Id,
            attemptNo,
            channel,
            result,
            kind,
            providerCode,
            providerMessage,
            latencyMs,
            outbox.RecipientHash));
    }

    private async Task<bool> ExistsAsync(string key)
    {
        var query = await _outboxRepository.GetQueryableAsync();
        return await _executer.AnyAsync(query.Where(x => x.IdempotencyKey == key));
    }
}
