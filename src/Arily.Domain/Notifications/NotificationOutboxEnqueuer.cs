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

public enum PriceAlertEnqueueStatus
{
    Enqueued = 0,
    AlreadyEnqueued = 1,
    InvalidPhone = 2,
    NoConsent = 3,
    /// <summary>Có consent nhưng không kênh nào dùng được. Không xếp PrintOnly vì in tờ giá cũ vô ích.</summary>
    NoChannel = 4
}

public enum PriceCommitmentEnqueueStatus
{
    Enqueued = 0,
    AlreadyEnqueued = 1,
    NotificationsDisabled = 2,
    InvalidPhone = 3,
    NoConsent = 4,
    NoChannel = 5
}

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
    private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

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
        IClock clock,
        Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        _configuration = configuration;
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
        if (farmer.IsAnonymized)
            return null; // P2-08: nông dân đã ẩn danh, không xếp tin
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

    public static string BuildPriceCommitmentSentIdempotencyKey(Guid commitmentId) => $"pc-sent:{commitmentId}";

    public static string BuildPriceCommitmentCancelledIdempotencyKey(Guid commitmentId) => $"pc-cancelled:{commitmentId}";

    /// <summary>
    /// Xếp tin "giá hẹn đã gửi" (P3-04b). Cần consent TicketNotification (tin giao dịch) theo kênh; không có consent hoặc
    /// không kênh nào dùng được thì bỏ qua, không ném lỗi. Không dùng PrintOnly. linkFactory chỉ được gọi khi chắc chắn sẽ xếp;
    /// trả null hoặc ném BusinessException thì tin vẫn gửi nhưng không có link. Không log SĐT/URL.
    /// </summary>
    public async Task<PriceCommitmentEnqueueStatus> EnqueuePriceCommitmentSentAsync(
        PriceCommitment commitment, Func<Task<string?>>? linkFactory)
    {
        var key = BuildPriceCommitmentSentIdempotencyKey(commitment.Id);
        var prepared = await PreparePriceCommitmentAsync(
            key, commitment.FarmerId, NotificationOutbox.TemplatePriceCommitmentSentV1);
        if (prepared.Status != PriceCommitmentEnqueueStatus.Enqueued)
            return prepared.Status;

        string? url = null;
        if (linkFactory != null)
        {
            try
            {
                url = await linkFactory();
            }
            catch (Volo.Abp.BusinessException)
            {
                url = null;
            }
        }

        var product = await _productRepository.FindAsync(commitment.ProductId);
        var model = new PriceCommitmentSentMessageModel(
            commitment.No, product?.Name ?? string.Empty, commitment.PricePerKg,
            commitment.HarvestFrom, commitment.HarvestTo, url);

        await InsertPriceCommitmentOutboxAsync(
            prepared, key, NotificationOutbox.TemplatePriceCommitmentSentV1, NotificationOutbox.SubjectPriceCommitmentSent,
            commitment.Id, JsonSerializer.Serialize(TemplateRenderer.BuildPriceCommitmentSentZnsParams(model)));
        return PriceCommitmentEnqueueStatus.Enqueued;
    }

    /// <summary>Xếp tin "giá hẹn đã bị huỷ" (P3-04b). Người gọi chỉ gọi khi trạng thái trước đó là Confirmed.</summary>
    public async Task<PriceCommitmentEnqueueStatus> EnqueuePriceCommitmentCancelledAsync(
        PriceCommitment commitment, string? reason)
    {
        var key = BuildPriceCommitmentCancelledIdempotencyKey(commitment.Id);
        var prepared = await PreparePriceCommitmentAsync(
            key, commitment.FarmerId, NotificationOutbox.TemplatePriceCommitmentCancelledV1);
        if (prepared.Status != PriceCommitmentEnqueueStatus.Enqueued)
            return prepared.Status;

        var model = new PriceCommitmentCancelledMessageModel(commitment.No, reason);
        await InsertPriceCommitmentOutboxAsync(
            prepared, key, NotificationOutbox.TemplatePriceCommitmentCancelledV1, NotificationOutbox.SubjectPriceCommitmentCancelled,
            commitment.Id, JsonSerializer.Serialize(TemplateRenderer.BuildPriceCommitmentCancelledZnsParams(model)));
        return PriceCommitmentEnqueueStatus.Enqueued;
    }

    private sealed record PriceCommitmentPrepared(
        PriceCommitmentEnqueueStatus Status, Farmer? Farmer, string E164, NotificationChannel Channel);

    private async Task<PriceCommitmentPrepared> PreparePriceCommitmentAsync(string key, Guid farmerId, string templateCode)
    {
        PriceCommitmentPrepared Stop(PriceCommitmentEnqueueStatus s) => new(s, null, string.Empty, NotificationChannel.PrintOnly);

        var setting = await GetSettingAsync();
        if (setting == null || !setting.IsEnabled)
            return Stop(PriceCommitmentEnqueueStatus.NotificationsDisabled);

        if (await ExistsAsync(key))
            return Stop(PriceCommitmentEnqueueStatus.AlreadyEnqueued);

        var farmer = await _farmerRepository.FindAsync(farmerId);
        if (farmer == null || farmer.IsAnonymized || !PhoneNumberNormalizer.TryNormalize(farmer.PhoneNumber, out var e164))
            return Stop(PriceCommitmentEnqueueStatus.InvalidPhone);

        var anyConsent = false;
        foreach (var channel in setting.GetChannels())
        {
            if (channel == NotificationChannel.PrintOnly)
                break;

            var consentChannel = ToConsentChannel(channel)!.Value;
            if (!await _consentChecker.HasConsentAsync(farmer.Id, ConsentPurpose.TicketNotification, consentChannel))
                continue;

            anyConsent = true;

            var sender = _senderResolver.Resolve(channel);
            var znsReady = channel != NotificationChannel.ZaloZns
                           || NotificationTemplateConfig.IsZnsConfiguredFor(_configuration, setting, templateCode);
            if (sender == null || !await sender.IsAvailableAsync(_currentTenant.Id) || !znsReady)
                continue;

            return new PriceCommitmentPrepared(PriceCommitmentEnqueueStatus.Enqueued, farmer, e164, channel);
        }

        return Stop(anyConsent ? PriceCommitmentEnqueueStatus.NoChannel : PriceCommitmentEnqueueStatus.NoConsent);
    }

    private Task InsertPriceCommitmentOutboxAsync(
        PriceCommitmentPrepared p, string key, string templateCode, string subjectType, Guid subjectId, string payloadJson)
    {
        var farmer = p.Farmer!;
        var outbox = NotificationOutbox.Create(
            _guidGenerator.Create(),
            _currentTenant.Id,
            _guidGenerator.Create(),
            key,
            p.Channel,
            templateCode,
            1,
            subjectType,
            subjectId,
            farmer.Id,
            _encryption.Encrypt(p.E164) ?? string.Empty,
            _hasher.Hash(p.E164),
            PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            payloadJson,
            NotificationBackoff.DefaultMaxAttempts,
            _clock.Now);
        return _outboxRepository.InsertAsync(outbox);
    }

    public static string BuildDebtLinkIdempotencyKey(Guid linkId) => $"debtlink:{linkId}";

    /// <summary>
    /// Xếp thông báo link công nợ (P1-02b). Chỉ xếp khi tenant bật thông báo, nông dân có consent DebtView/WebLink
    /// VÀ consent TicketNotification cho ít nhất một kênh (cùng cách kiểm như phiếu cân). Không có consent: không xếp, trả cờ, không ném lỗi.
    /// Có consent nhưng kênh chưa dùng được (vd chưa cấu hình mẫu ZNS link công nợ): xếp PrintOnly như phiếu cân.
    /// Payload chứa URL kèm token; NotificationOutbox.ScrubPayload xoá sau khi xử lý xong. Không log URL/token/SĐT.
    /// </summary>
    public async Task<(DebtLinkEnqueueStatus Status, NotificationOutbox? Outbox)> EnqueueDebtLinkAsync(
        Guid farmerId, Guid linkId, string url, DateTime expiresAt)
    {
        var setting = await GetSettingAsync();
        if (setting == null || !setting.IsEnabled)
            return (DebtLinkEnqueueStatus.NotificationsDisabled, null);

        if (string.IsNullOrWhiteSpace(url))
            return (DebtLinkEnqueueStatus.TokenNotAvailable, null);

        var key = BuildDebtLinkIdempotencyKey(linkId);
        if (await ExistsAsync(key))
            return (DebtLinkEnqueueStatus.AlreadyEnqueued, null);

        var farmer = await _farmerRepository.GetAsync(farmerId);

        if (!await _consentChecker.HasConsentAsync(farmer.Id, ConsentPurpose.DebtView, ConsentChannel.WebLink))
            return (DebtLinkEnqueueStatus.NoDebtViewConsent, null);

        if (farmer.IsAnonymized || !PhoneNumberNormalizer.TryNormalize(farmer.PhoneNumber, out var e164))
            return (DebtLinkEnqueueStatus.InvalidPhone, null);

        var anyChannelConsent = false;
        var chosen = NotificationChannel.PrintOnly;
        var skipped = new List<(NotificationChannel Channel, NotificationFailureKind Kind, string Code)>();

        foreach (var channel in setting.GetChannels())
        {
            if (channel == NotificationChannel.PrintOnly)
                break;

            var consentChannel = ToConsentChannel(channel)!.Value;
            if (!await _consentChecker.HasConsentAsync(farmer.Id, ConsentPurpose.TicketNotification, consentChannel))
            {
                skipped.Add((channel, NotificationFailureKind.NoConsent, "NO_CONSENT"));
                continue;
            }

            anyChannelConsent = true;

            var sender = _senderResolver.Resolve(channel);
            var znsReady = channel != NotificationChannel.ZaloZns
                           || setting.IsZnsConfiguredFor(NotificationOutbox.TemplateDebtLinkV1);
            if (sender == null || !await sender.IsAvailableAsync(_currentTenant.Id) || !znsReady)
            {
                skipped.Add((channel, NotificationFailureKind.Permanent, "CHANNEL_UNAVAILABLE"));
                continue;
            }

            chosen = channel;
            break;
        }

        if (!anyChannelConsent)
            return (DebtLinkEnqueueStatus.NoChannelConsent, null);

        var model = new DebtLinkMessageModel(
            string.IsNullOrWhiteSpace(_currentTenant.Name) ? "Arily" : _currentTenant.Name!,
            url,
            expiresAt);
        var payloadJson = JsonSerializer.Serialize(TemplateRenderer.BuildDebtLinkZnsParams(model));

        var outbox = NotificationOutbox.Create(
            _guidGenerator.Create(),
            _currentTenant.Id,
            _guidGenerator.Create(),
            key,
            chosen,
            NotificationOutbox.TemplateDebtLinkV1,
            1,
            NotificationOutbox.SubjectDebtLink,
            linkId,
            farmer.Id,
            _encryption.Encrypt(e164) ?? string.Empty,
            _hasher.Hash(e164),
            PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            payloadJson,
            chosen == NotificationChannel.PrintOnly ? 1 : NotificationBackoff.DefaultMaxAttempts,
            _clock.Now);

        await _outboxRepository.InsertAsync(outbox);

        foreach (var s in skipped)
        {
            await WriteLogAsync(outbox, 0, s.Channel, NotificationLogResult.Skipped, s.Kind, s.Code, null, 0);
        }

        return (DebtLinkEnqueueStatus.Enqueued, outbox);
    }

    public static string BuildPriceAlertIdempotencyKey(Guid productId, DateOnly vnDate, Guid farmerId)
        => $"pricealert:{productId:N}:{vnDate.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture)}:{farmerId:N}";

    /// <summary>
    /// Xếp tin báo giá cho 1 nông dân (P1-05b). Người gọi đã lọc: tenant bật PriceAlertEnabled, nông dân Active.
    /// Chọn kênh đầu tiên trong thứ tự của tenant mà nông dân có consent PriceAlert đúng kênh và kênh dùng được
    /// (ZNS cần mẫu báo giá). Có consent nhưng không kênh nào dùng được: không xếp (NoChannel), không dùng PrintOnly.
    /// Không consent kênh nào: không xếp (NoConsent). Khoá idempotency theo sản phẩm/ngày VN/nông dân nên tối đa 1 tin mỗi ngày.
    /// Không log SĐT.
    /// </summary>
    public async Task<PriceAlertEnqueueStatus> EnqueuePriceAlertAsync(
        TenantNotificationSetting setting, Farmer farmer, Guid productId, DateOnly vnDate, PriceAlertMessageModel model)
    {
        var key = BuildPriceAlertIdempotencyKey(productId, vnDate, farmer.Id);
        if (await ExistsAsync(key))
            return PriceAlertEnqueueStatus.AlreadyEnqueued;

        if (farmer.IsAnonymized || !PhoneNumberNormalizer.TryNormalize(farmer.PhoneNumber, out var e164))
            return PriceAlertEnqueueStatus.InvalidPhone;

        var anyConsent = false;
        NotificationChannel? chosenChannel = null;

        foreach (var channel in setting.GetChannels())
        {
            if (channel == NotificationChannel.PrintOnly)
                break;

            var consentChannel = ToConsentChannel(channel)!.Value;
            if (!await _consentChecker.HasConsentAsync(farmer.Id, ConsentPurpose.PriceAlert, consentChannel))
                continue;

            anyConsent = true;

            var sender = _senderResolver.Resolve(channel);
            var znsReady = channel != NotificationChannel.ZaloZns
                           || setting.IsZnsConfiguredFor(NotificationOutbox.TemplatePriceAlertV1);
            if (sender == null || !await sender.IsAvailableAsync(_currentTenant.Id) || !znsReady)
                continue;

            chosenChannel = channel;
            break;
        }

        if (!anyConsent)
            return PriceAlertEnqueueStatus.NoConsent;
        if (chosenChannel == null)
            return PriceAlertEnqueueStatus.NoChannel;
        var chosen = chosenChannel.Value;

        var outbox = NotificationOutbox.Create(
            _guidGenerator.Create(),
            _currentTenant.Id,
            _guidGenerator.Create(),
            key,
            chosen,
            NotificationOutbox.TemplatePriceAlertV1,
            1,
            NotificationOutbox.SubjectPriceAlert,
            productId,
            farmer.Id,
            _encryption.Encrypt(e164) ?? string.Empty,
            _hasher.Hash(e164),
            PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            JsonSerializer.Serialize(TemplateRenderer.BuildPriceAlertZnsParams(model)),
            chosen == NotificationChannel.PrintOnly ? 1 : NotificationBackoff.DefaultMaxAttempts,
            _clock.Now);

        await _outboxRepository.InsertAsync(outbox);

        return PriceAlertEnqueueStatus.Enqueued;
    }

    /// <summary>
    /// Khoá idempotency tin kết quả khiếu nại. resolutionVersion = số lần đã mở lại (ReopenCount) tại thời điểm kết thúc:
    /// kết thúc lần đầu = 0, mở lại rồi kết thúc lại = 1 (tin mới).
    /// </summary>
    public static string BuildDisputeResultIdempotencyKey(Guid disputeId, int resolutionVersion)
        => $"dispute:{disputeId:N}:{resolutionVersion}";

    /// <summary>
    /// Xếp tin báo kết quả khiếu nại (P1-03c) cho nông dân. Chỉ xếp khi khiếu nại đang Resolved, tenant bật thông báo và
    /// nông dân có consent TicketNotification cho ít nhất một kênh (cùng cách kiểm như phiếu cân). Không có consent: không xếp,
    /// trả cờ, không ném lỗi. Có consent nhưng kênh chưa dùng được (vd chưa có mẫu ZNS kết quả khiếu nại): xếp PrintOnly.
    /// Payload không chứa link/token. Không log SĐT, lý do, ghi chú.
    /// </summary>
    /// <param name="adjustmentAmount">Số tiền điều chỉnh (VND) nếu có; ≤ 0 hoặc null thì không đưa vào tin.</param>
    public async Task<(DisputeResultEnqueueStatus Status, NotificationOutbox? Outbox)> EnqueueDisputeResultAsync(
        Disputes.Dispute dispute, decimal? adjustmentAmount = null)
    {
        if (dispute.Status != DisputeStatus.Resolved)
            return (DisputeResultEnqueueStatus.NotResolved, null);

        var setting = await GetSettingAsync();
        if (setting == null || !setting.IsEnabled)
            return (DisputeResultEnqueueStatus.NotificationsDisabled, null);

        var key = BuildDisputeResultIdempotencyKey(dispute.Id, dispute.ReopenCount);
        if (await ExistsAsync(key))
            return (DisputeResultEnqueueStatus.AlreadyEnqueued, null);

        var farmer = await _farmerRepository.GetAsync(dispute.FarmerId);

        if (farmer.IsAnonymized || !PhoneNumberNormalizer.TryNormalize(farmer.PhoneNumber, out var e164))
            return (DisputeResultEnqueueStatus.InvalidPhone, null);

        var anyChannelConsent = false;
        var chosen = NotificationChannel.PrintOnly;
        var skipped = new List<(NotificationChannel Channel, NotificationFailureKind Kind, string Code)>();

        foreach (var channel in setting.GetChannels())
        {
            if (channel == NotificationChannel.PrintOnly)
                break;

            var consentChannel = ToConsentChannel(channel)!.Value;
            if (!await _consentChecker.HasConsentAsync(farmer.Id, ConsentPurpose.TicketNotification, consentChannel))
            {
                skipped.Add((channel, NotificationFailureKind.NoConsent, "NO_CONSENT"));
                continue;
            }

            anyChannelConsent = true;

            var sender = _senderResolver.Resolve(channel);
            var znsReady = channel != NotificationChannel.ZaloZns
                           || setting.IsZnsConfiguredFor(NotificationOutbox.TemplateDisputeResultV1);
            if (sender == null || !await sender.IsAvailableAsync(_currentTenant.Id) || !znsReady)
            {
                skipped.Add((channel, NotificationFailureKind.Permanent, "CHANNEL_UNAVAILABLE"));
                continue;
            }

            chosen = channel;
            break;
        }

        if (!anyChannelConsent)
            return (DisputeResultEnqueueStatus.NoChannelConsent, null);

        var model = new DisputeResultMessageModel(
            dispute.DisputeNo,
            dispute.Outcome,
            adjustmentAmount,
            dispute.ResolutionNote,
            string.IsNullOrWhiteSpace(_currentTenant.Name) ? "Thương lái" : _currentTenant.Name!);
        var payloadJson = JsonSerializer.Serialize(TemplateRenderer.BuildDisputeResultZnsParams(model));

        var outbox = NotificationOutbox.Create(
            _guidGenerator.Create(),
            _currentTenant.Id,
            _guidGenerator.Create(),
            key,
            chosen,
            NotificationOutbox.TemplateDisputeResultV1,
            1,
            NotificationOutbox.SubjectDisputeResult,
            dispute.Id,
            farmer.Id,
            _encryption.Encrypt(e164) ?? string.Empty,
            _hasher.Hash(e164),
            PiiMasker.MaskPhone(farmer.PhoneNumber) ?? string.Empty,
            payloadJson,
            chosen == NotificationChannel.PrintOnly ? 1 : NotificationBackoff.DefaultMaxAttempts,
            _clock.Now);

        await _outboxRepository.InsertAsync(outbox);

        foreach (var s in skipped)
        {
            await WriteLogAsync(outbox, 0, s.Channel, NotificationLogResult.Skipped, s.Kind, s.Code, null, 0);
        }

        return (DisputeResultEnqueueStatus.Enqueued, outbox);
    }

    /// <summary>
    /// Tạo outbox cho kênh kế tiếp (sau kênh của outbox lỗi) cùng CorrelationId. Kênh cần consent và sender khả dụng;
    /// PrintOnly không cần. Trả null nếu hết kênh.
    /// </summary>
    public async Task<NotificationOutbox?> CreateFallbackAsync(NotificationOutbox failed, TenantNotificationSetting setting)
    {
        var channels = setting.GetChannels().ToList();
        // Kênh đã đi qua (kể cả kênh vừa lỗi) thì bỏ; PrintOnly luôn là điểm cuối nếu có trong danh sách.
        var isDebtLink = failed.SubjectType == NotificationOutbox.SubjectDebtLink;
        var isPriceAlert = failed.SubjectType == NotificationOutbox.SubjectPriceAlert;
        // Tin báo giá chỉ cần consent PriceAlert theo kênh; các loại khác dùng TicketNotification.
        var channelPurpose = isPriceAlert ? ConsentPurpose.PriceAlert : ConsentPurpose.TicketNotification;
        var index = channels.IndexOf(failed.Channel);
        var remaining = index >= 0 ? channels.Skip(index + 1) : channels.Where(c => c > failed.Channel);

        foreach (var channel in remaining)
        {
            // Báo giá không in giấy: giá đã cũ khi in.
            if ((isPriceAlert || failed.IsPriceCommitment) && channel == NotificationChannel.PrintOnly)
                continue;

            if (channel != NotificationChannel.PrintOnly)
            {
                var sender = _senderResolver.Resolve(channel);
                if (sender == null || !await sender.IsAvailableAsync(failed.TenantId))
                    continue;

                var consentChannel = ToConsentChannel(channel)!.Value;
                if (!await _consentChecker.HasConsentAsync(failed.FarmerId, channelPurpose, consentChannel))
                    continue;

                if (channel == NotificationChannel.ZaloZns
                    && !NotificationTemplateConfig.IsZnsConfiguredFor(_configuration, setting, failed.TemplateCode))
                    continue;
            }

            if (isDebtLink
                && !await _consentChecker.HasConsentAsync(failed.FarmerId, ConsentPurpose.DebtView, ConsentChannel.WebLink))
                continue;

            // Tin kết quả khiếu nại: lấy khoá gốc (có resolutionVersion) làm tiền tố để lần kết thúc sau không đụng khoá fallback cũ.
            var key = isDebtLink
                ? $"{BuildDebtLinkIdempotencyKey(failed.SubjectId)}:{channel}"
                : (isPriceAlert || failed.IsPriceCommitment || failed.SubjectType == NotificationOutbox.SubjectDisputeResult)
                    ? $"{failed.IdempotencyKey}:{channel}"
                    : BuildIdempotencyKey(failed.TenantId, failed.SubjectId, channel);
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
