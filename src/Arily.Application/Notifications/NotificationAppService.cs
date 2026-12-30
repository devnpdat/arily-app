using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Encryption;

namespace Arily.Notifications;

/// <summary>Quyền kiểm tra ở Controller. DTO chỉ có SĐT đã che; không log SĐT hay token.</summary>
[RemoteService(IsEnabled = false)]
public class NotificationAppService : ArilyAppService, INotificationAppService
{
    public const int MaxManualResendPerTicketPerDay = 5;

    private readonly IRepository<NotificationOutbox, Guid> _repository;
    private readonly NotificationOutboxEnqueuer _enqueuer;
    private readonly IConsentChecker _consentChecker;

    public NotificationAppService(
        IRepository<NotificationOutbox, Guid> repository,
        NotificationOutboxEnqueuer enqueuer,
        IConsentChecker consentChecker)
    {
        _repository = repository;
        _enqueuer = enqueuer;
        _consentChecker = consentChecker;
    }

    public async Task<PagedResultDto<NotificationDto>> GetListAsync(GetNotificationListInput input)
    {
        var query = (await _repository.GetQueryableAsync())
            .WhereIf(input.WeighingTicketId.HasValue,
                x => x.SubjectType == NotificationOutbox.SubjectWeighingTicket && x.SubjectId == input.WeighingTicketId!.Value)
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value);

        var total = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                 .Skip(input.SkipCount)
                 .Take(Math.Clamp(input.MaxResultCount, 1, 200)));

        return new PagedResultDto<NotificationDto>(total, items.Select(Map).ToList());
    }

    public async Task<NotificationDto> ResendAsync(Guid id)
    {
        var source = await FindAsync(id);

        // Link công nợ: token đã bị xoá khỏi payload, gửi lại phải cấp link mới (P1-02b).
        // Báo giá: giá đã cũ, không gửi lại.
        if (source.SubjectType == NotificationOutbox.SubjectDebtLink
            || source.SubjectType == NotificationOutbox.SubjectPriceAlert
            || source.IsPriceCommitment)
            throw new BusinessException(ArilyDomainErrorCodes.NotificationResendNotAllowed);

        if (source.Status == NotificationStatus.Pending || source.Status == NotificationStatus.Sending)
            throw new BusinessException(ArilyDomainErrorCodes.NotificationResendInProgress);

        if (source.Status != NotificationStatus.Failed
            && source.Status != NotificationStatus.Cancelled
            && source.Status != NotificationStatus.DeadLetter)
            throw new BusinessException(ArilyDomainErrorCodes.NotificationResendNotAllowed);

        var consentChannel = NotificationOutboxEnqueuer.ToConsentChannel(source.Channel);
        if (consentChannel != null
            && !await _consentChecker.HasConsentAsync(source.FarmerId, ConsentPurpose.TicketNotification, consentChannel.Value))
            throw new BusinessException(ArilyDomainErrorCodes.NotificationNoConsent);

        var dayStart = Clock.Now.Date;
        var manualMarker = ":manual:";
        var manualQuery = (await _repository.GetQueryableAsync())
            .Where(x => x.SubjectType == source.SubjectType
                        && x.SubjectId == source.SubjectId
                        && x.IdempotencyKey.Contains(manualMarker));
        var manualAll = await AsyncExecuter.CountAsync(manualQuery);
        var manualToday = await AsyncExecuter.CountAsync(manualQuery.Where(x => x.CreationTime >= dayStart));
        if (manualToday >= MaxManualResendPerTicketPerDay)
            throw new BusinessException(ArilyDomainErrorCodes.NotificationResendLimit);

        var created = await _enqueuer.CreateResendAsync(source, manualAll + 1);
        return Map(created);
    }

    private async Task<NotificationOutbox> FindAsync(Guid id)
    {
        var query = (await _repository.GetQueryableAsync()).Where(x => x.Id == id);
        var item = await AsyncExecuter.FirstOrDefaultAsync(query);
        return item ?? throw new EntityNotFoundException(typeof(NotificationOutbox), id);
    }

    private static NotificationDto Map(NotificationOutbox x) => new()
    {
        Id = x.Id,
        CorrelationId = x.CorrelationId,
        Channel = x.Channel,
        Status = x.Status,
        TemplateCode = x.TemplateCode,
        SubjectId = x.SubjectId,
        FarmerId = x.FarmerId,
        RecipientMasked = x.RecipientMasked,
        AttemptCount = x.AttemptCount,
        MaxAttempts = x.MaxAttempts,
        NextAttemptAt = x.NextAttemptAt,
        LastFailureKind = x.LastFailureKind,
        LastError = x.LastError,
        SentAt = x.SentAt,
        CreationTime = x.CreationTime
    };
}

[RemoteService(IsEnabled = false)]
public class NotificationSettingAppService : ArilyAppService, INotificationSettingAppService
{
    private readonly IRepository<TenantNotificationSetting, Guid> _repository;
    private readonly IStringEncryptionService _encryption;

    public NotificationSettingAppService(
        IRepository<TenantNotificationSetting, Guid> repository,
        IStringEncryptionService encryption)
    {
        _repository = repository;
        _encryption = encryption;
    }

    public async Task<TenantNotificationSettingDto> GetAsync()
    {
        var setting = await FindAsync();
        return Map(setting ?? new TenantNotificationSetting(Guid.Empty, CurrentTenant.Id));
    }

    public async Task<TenantNotificationSettingDto> UpdateAsync(UpdateTenantNotificationSettingInput input)
    {
        if (!TenantNotificationSetting.IsValidOrder(input.EnabledChannelsOrder))
            throw new BusinessException(ArilyDomainErrorCodes.NotificationSettingInvalid);

        var setting = await FindAsync();
        var isNew = setting == null;
        setting ??= new TenantNotificationSetting(GuidGenerator.Create(), CurrentTenant.Id);

        setting.Update(input.EnabledChannelsOrder.Trim(), input.ZnsOaId, input.ZnsTemplateIdTicket,
            input.RetentionMonthsLog, input.IsEnabled, input.ZnsTemplateIdDebtLink, input.ZnsTemplateIdDisputeResult,
            input.PriceAlertEnabled, input.ZnsTemplateIdPriceAlert);
        if (!string.IsNullOrWhiteSpace(input.ZnsAccessToken))
            setting.SetManualZnsAccessTokenEncrypted(_encryption.Encrypt(input.ZnsAccessToken.Trim())!);

        var usesZns = setting.GetChannels().Contains(NotificationChannel.ZaloZns);
        if (setting.IsEnabled && usesZns && !setting.ZnsHasCredentials)
            throw new BusinessException(ArilyDomainErrorCodes.NotificationZnsNotConfigured);

        if (isNew)
            await _repository.InsertAsync(setting);
        else
            await _repository.UpdateAsync(setting);

        return Map(setting);
    }

    private async Task<TenantNotificationSetting?> FindAsync()
    {
        var query = await _repository.GetQueryableAsync();
        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }

    private static TenantNotificationSettingDto Map(TenantNotificationSetting x) => new()
    {
        EnabledChannelsOrder = x.EnabledChannelsOrder,
        ZnsOaId = x.ZnsOaId,
        ZnsTemplateIdTicket = x.ZnsTemplateIdTicket,
        ZnsTemplateIdDebtLink = x.ZnsTemplateIdDebtLink,
        ZnsTemplateIdDisputeResult = x.ZnsTemplateIdDisputeResult,
        ZnsTemplateIdPriceAlert = x.ZnsTemplateIdPriceAlert,
        PriceAlertEnabled = x.PriceAlertEnabled,
        HasZnsAccessToken = x.HasZnsAccessToken,
        ZnsConnectedViaOAuth = x.HasZnsRefreshToken,
        ZnsTokenStatus = x.ZnsTokenStatus,
        ZnsNeedsReconnect = x.ZnsNeedsReconnect,
        ZnsAccessTokenExpiresAt = x.ZnsAccessTokenExpiresAt,
        RetentionMonthsLog = x.RetentionMonthsLog,
        IsEnabled = x.IsEnabled
    };
}
