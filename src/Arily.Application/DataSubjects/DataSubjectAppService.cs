using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Consents;
using Arily.Crm;
using Arily.Disputes;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Finance;
using Arily.Notifications;
using Arily.Permissions;
using Arily.Redis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Arily.DataSubjects;

/// <summary>
/// Quyền của chủ thể dữ liệu theo NĐ 13/2023 (P2-08): xuất toàn bộ dữ liệu một nông dân và ẩn danh hoá thật.
/// Ẩn danh hoá GIỮ nguyên số liệu sổ nợ, phiếu cân, đơn mua, ứng, thanh toán; chỉ ghi đè thông tin định danh.
/// Không log SĐT, toạ độ, địa chỉ. Nhật ký DataSubjectRequest không chứa nội dung đã xuất.
/// </summary>
[RemoteService(IsEnabled = false)]
[Authorize(ArilyPermissions.DataSubject.Default)]
public class DataSubjectAppService : ArilyAppService, IDataSubjectAppService
{
    public const int MaxRowsPerGroup = 10_000;
    public const string CreditStatementRevokeReasonOnAnonymize = "Chủ thể dữ liệu yêu cầu xoá";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly IRepository<FarmerGarden, Guid> _gardens;
    private readonly IRepository<ConsentRecord, Guid> _consents;
    private readonly IRepository<PurchaseOrder, Guid> _orders;
    private readonly IRepository<WeighingTicket, Guid> _tickets;
    private readonly IRepository<PurchaseAdvance, Guid> _advances;
    private readonly IRepository<FarmerPayment, Guid> _payments;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgers;
    private readonly IRepository<FarmerBankAccount, Guid> _bankAccounts;
    private readonly IRepository<FarmerPaymentIntent, Guid> _paymentIntents;
    private readonly IRepository<Dispute, Guid> _disputes;
    private readonly IRepository<DisputeEvent, Guid> _disputeEvents;
    private readonly IRepository<CreditStatementIssue, Guid> _creditIssues;
    private readonly IRepository<PriceCommitment, Guid> _commitments;
    private readonly IRepository<HarvestForecast, Guid> _forecasts;
    private readonly IRepository<FarmingDiaryEntry, Guid> _diaryEntries;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _diaryAttachments;
    private readonly IRepository<FarmerAccessLink, Guid> _links;
    private readonly IRepository<FarmerLinkAccessLog, Guid> _linkLogs;
    private readonly IRepository<NotificationOutbox, Guid> _outbox;
    private readonly IRepository<DataSubjectRequest, Guid> _requests;
    private readonly IRepository<PurchaseStatementLine, Guid> _statementLines;
    private readonly IFarmerMediaStore _mediaStore;
    private readonly IConsentCache _consentCache;
    private readonly IRedisService _redis;

    public DataSubjectAppService(
        IRepository<Farmer, Guid> farmers,
        IRepository<FarmerGarden, Guid> gardens,
        IRepository<ConsentRecord, Guid> consents,
        IRepository<PurchaseOrder, Guid> orders,
        IRepository<WeighingTicket, Guid> tickets,
        IRepository<PurchaseAdvance, Guid> advances,
        IRepository<FarmerPayment, Guid> payments,
        IRepository<FarmerDebtLedger, Guid> ledgers,
        IRepository<FarmerBankAccount, Guid> bankAccounts,
        IRepository<FarmerPaymentIntent, Guid> paymentIntents,
        IRepository<Dispute, Guid> disputes,
        IRepository<DisputeEvent, Guid> disputeEvents,
        IRepository<CreditStatementIssue, Guid> creditIssues,
        IRepository<PriceCommitment, Guid> commitments,
        IRepository<HarvestForecast, Guid> forecasts,
        IRepository<FarmingDiaryEntry, Guid> diaryEntries,
        IRepository<FarmingDiaryAttachment, Guid> diaryAttachments,
        IRepository<FarmerAccessLink, Guid> links,
        IRepository<FarmerLinkAccessLog, Guid> linkLogs,
        IRepository<NotificationOutbox, Guid> outbox,
        IRepository<DataSubjectRequest, Guid> requests,
        IRepository<PurchaseStatementLine, Guid> statementLines,
        IFarmerMediaStore mediaStore,
        IConsentCache consentCache,
        IRedisService redis)
    {
        _farmers = farmers;
        _gardens = gardens;
        _consents = consents;
        _orders = orders;
        _tickets = tickets;
        _advances = advances;
        _payments = payments;
        _ledgers = ledgers;
        _bankAccounts = bankAccounts;
        _paymentIntents = paymentIntents;
        _disputes = disputes;
        _disputeEvents = disputeEvents;
        _creditIssues = creditIssues;
        _commitments = commitments;
        _forecasts = forecasts;
        _diaryEntries = diaryEntries;
        _diaryAttachments = diaryAttachments;
        _links = links;
        _linkLogs = linkLogs;
        _outbox = outbox;
        _requests = requests;
        _statementLines = statementLines;
        _mediaStore = mediaStore;
        _consentCache = consentCache;
        _redis = redis;
    }

    // ──────────────────────────────────────────────
    // EXPORT
    // ──────────────────────────────────────────────
    [Authorize(ArilyPermissions.DataSubject.Export)]
    public async Task<IRemoteStreamContent> ExportAsync(Guid farmerId)
    {
        var farmer = await GetFarmerAsync(farmerId);
        var now = Clock.Now;

        var orderIds = (await _orders.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).Select(x => x.Id);
        var linkIds = (await _links.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).Select(x => x.Id);

        var dto = new DataSubjectExportDto
        {
            ExportedAt = now,
            MaxRowsPerGroup = MaxRowsPerGroup,
            Farmer = new
            {
                farmer.Id,
                farmer.Code,
                farmer.FullName,
                farmer.NickName,
                farmer.PhoneNumber,
                farmer.ProvinceCode,
                farmer.DistrictCode,
                farmer.WardCode,
                farmer.Address,
                farmer.Latitude,
                farmer.Longitude,
                farmer.ReputationScore,
                farmer.Note,
                farmer.Status,
                farmer.IsAnonymized,
                farmer.AnonymizedAt,
                farmer.CreationTime
            }
        };

        dto.Gardens = await GroupAsync((await _gardens.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), g => new
        {
            g.Id, g.ProductCategoryId, g.GardenName, g.AreaHectare, g.EstimatedYieldKg,
            g.Latitude, g.Longitude, g.Address, g.Note,
            g.BoundaryGeoJson, g.BoundaryAreaHectare, g.GrowingAreaCode, g.CreationTime
        });
        dto.Consents = await GroupAsync((await _consents.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), c => new
        {
            c.Id, c.Purpose, c.Channel, c.PolicyVersionId, c.CollectedVia, c.GrantedAt, c.RecordedAt,
            c.EvidenceNote, c.WithdrawnAt, c.WithdrawnVia, c.ExpiresAt
        });
        dto.PurchaseOrders = await GroupAsync((await _orders.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), o => new
        {
            o.Id, o.OrderNo, o.SessionId, o.GardenId, o.ProductId, o.PurchaseDate, o.ExpectedQuantityKg, o.UnitPrice,
            o.GrossAmount, o.AdvanceAmount, o.LossAmount, o.NetPayableAmount, o.Status, o.Note, o.CancelReason, o.CancelledTime
        });
        dto.WeighingTickets = await GroupAsync((await _tickets.GetQueryableAsync()).Where(x => orderIds.Contains(x.PurchaseOrderId)), t => new
        {
            t.Id, t.PurchaseOrderId, t.TicketNo, t.GrossWeightKg, t.TareWeightKg, t.NetWeightKg, t.ImpurityPercent,
            t.MoisturePercent, t.ImpurityKg, t.MoistureKg, t.PayableWeightKg, t.WeighedAt, t.Note, t.ScaleCode
        });
        dto.Advances = await GroupAsync((await _advances.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), a => new
        {
            a.Id, a.PurchaseOrderId, a.Amount, a.PaymentMethod, a.AdvancedAt, a.Note
        });
        dto.Payments = await GroupAsync((await _payments.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), p => new
        {
            p.Id, p.PurchaseOrderId, p.Amount, p.PaymentMethod, p.PaidAt, p.BankReference, p.Note
        });
        dto.DebtLedger = await GroupAsync((await _ledgers.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), l => new
        {
            l.Id, l.PurchaseOrderId, l.LedgerType, l.Amount, l.RunningBalance, l.ReferenceNo, l.SourceWeighingTicketId, l.TransactionDate, l.Note
        });
        // Số tài khoản đầy đủ không xuất ra tệp: chỉ 4 số cuối.
        dto.BankAccounts = await GroupAsync((await _bankAccounts.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), b => new
        {
            b.Id, b.BankBin, b.AccountNumberLast4, b.AccountHolderName, b.IsDefault, b.IsActive
        });
        dto.Disputes = await GroupAsync((await _disputes.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), d => new
        {
            d.Id, d.DisputeNo, d.SubjectType, d.SubjectId, d.PurchaseOrderId, d.QuickReason, d.FarmerNote, d.Status,
            d.Outcome, d.ResolutionNote, d.OpenedAt, d.DueAt, d.ResolvedAt
        });
        dto.PriceCommitments = await GroupAsync((await _commitments.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), c => new
        {
            c.Id, c.No, c.ProductId, c.GardenId, c.PricePerKg, c.EstimatedKg, c.HarvestFrom, c.HarvestTo, c.Note,
            c.Status, c.TraderConfirmedAt, c.ConfirmedAt, c.RejectedAt, c.RejectReason, c.CancelledAt, c.CancelReason
        });
        dto.HarvestForecasts = await GroupAsync((await _forecasts.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), f => new
        {
            f.Id, f.GardenId, f.ProductId, f.ExpectedFrom, f.ExpectedTo, f.EstimatedKg, f.Source, f.Status, f.Note
        });

        // Bản sao sổ giao dịch đã phát hành: chỉ siêu dữ liệu, không có chữ ký và mã băm.
        dto.CreditStatementIssues = await GroupAsync((await _creditIssues.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), s => new
        {
            s.Id, s.ReferenceNo, s.PeriodFrom, s.PeriodTo, s.TotalGoodsAmount, s.TotalPaidAmount, s.EndingBalance,
            s.IssuedAt, s.ExpiresAt, s.RevokedAt, s.RevokeReason
        });

        // Nhật ký canh tác: nhóm "FarmingDiary" gồm bản ghi, kèm siêu dữ liệu tệp (không có nội dung tệp, không có khoá lưu trữ).
        var entryGroup = await GroupAsync((await _diaryEntries.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), e => new
        {
            e.Id, e.GardenId, e.EventType, e.PerformedOn, e.Note, e.InputName, e.Dosage, e.Source, e.CreationTime
        });
        var attachmentGroup = await GroupAsync((await _diaryAttachments.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), a => new
        {
            a.Id, a.EntryId, a.Kind, a.ContentType, a.SizeBytes, a.CreationTime
        });
        dto.FarmingDiary = new DataSubjectExportGroup
        {
            Items = new List<object>
            {
                new { Entries = entryGroup.Items, EntriesTruncated = entryGroup.Truncated,
                      Files = attachmentGroup.Items, FilesTruncated = attachmentGroup.Truncated }
            },
            Truncated = entryGroup.Truncated || attachmentGroup.Truncated
        };

        dto.AccessLinks = await GroupAsync((await _links.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), l => new
        {
            l.Id, l.TokenPrefix, l.Scope, l.ExpiresAt, l.RevokedAt, l.RevokeReason, l.AccessCount, l.LastAccessAt, l.CreationTime
        });
        dto.LinkAccessLogs = await GroupAsync(
            (await _linkLogs.GetQueryableAsync()).Where(x => x.LinkId != null && linkIds.Contains(x.LinkId.Value)),
            l => new { l.Id, l.LinkId, l.Result, l.CreationTime });
        dto.LinkAccessLogs.TotalCount = await AsyncExecuter.CountAsync(
            (await _linkLogs.GetQueryableAsync()).Where(x => x.LinkId != null && linkIds.Contains(x.LinkId.Value)));
        // Lịch sử tin nhắn: chỉ kênh, mẫu, trạng thái và thời gian. Không có người nhận, không có nội dung.
        dto.Messages = await GroupAsync((await _outbox.GetQueryableAsync()).Where(x => x.FarmerId == farmerId), m => new
        {
            m.Id, m.Channel, m.TemplateCode, m.SubjectType, m.Status, m.AttemptCount, m.CreationTime, m.SentAt
        });

        await _requests.InsertAsync(new DataSubjectRequest(
            GuidGenerator.Create(), CurrentTenant.Id, farmerId, DataSubjectRequestType.Export, CurrentUser.Id, now, null));

        Logger.LogInformation("DataSubjectExport: farmerId={FarmerId}", farmerId);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(dto, JsonOptions);
        return new RemoteStreamContent(new MemoryStream(bytes), $"du-lieu-nong-dan-{farmerId:N}.json", "application/json");
    }

    private async Task<DataSubjectExportGroup> GroupAsync<T>(IQueryable<T> query, Func<T, object> map)
        where T : class, IEntity<Guid>
    {
        var rows = await AsyncExecuter.ToListAsync(query.OrderBy(x => x.Id).Take(MaxRowsPerGroup + 1));
        return new DataSubjectExportGroup
        {
            Truncated = rows.Count > MaxRowsPerGroup,
            Items = rows.Take(MaxRowsPerGroup).Select(map).ToList()
        };
    }

    // ──────────────────────────────────────────────
    // ANONYMIZE
    // ──────────────────────────────────────────────
    [Authorize(ArilyPermissions.DataSubject.Anonymize)]
    public async Task AnonymizeAsync(Guid farmerId, AnonymizeFarmerInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Reason))
            throw new BusinessException(ArilyDomainErrorCodes.DataSubjectReasonRequired);

        // W-18 #4b: tắt lọc xoá mềm cho cả lần ẩn danh, để farmer/vườn/đơn/... đã xoá mềm cũng được xử lý.
        using var includeDeleted = DataFilter.Disable<ISoftDelete>();

        var farmer = await GetFarmerAsync(farmerId);
        if (farmer.IsAnonymized)
            throw new BusinessException(ArilyDomainErrorCodes.DataSubjectAlreadyAnonymized);

        var confirm = input.ConfirmFarmerCode?.Trim();
        if (string.IsNullOrEmpty(confirm)
            || !(string.Equals(confirm, farmer.Code, StringComparison.OrdinalIgnoreCase)
                 || string.Equals(confirm, farmer.FullName, StringComparison.OrdinalIgnoreCase)))
            throw new BusinessException(ArilyDomainErrorCodes.DataSubjectConfirmCodeMismatch);

        var now = Clock.Now;

        farmer.Anonymize(now);
        await _farmers.UpdateAsync(farmer);

        // Vườn: bỏ toạ độ, ranh giới, địa chỉ; giữ tên dạng "Vườn N" và diện tích.
        var gardens = await AsyncExecuter.ToListAsync(
            (await _gardens.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).OrderBy(x => x.CreationTime).ThenBy(x => x.Id));
        var gardenIds = gardens.Select(x => x.Id).ToList();
        for (var i = 0; i < gardens.Count; i++)
            gardens[i].Anonymize($"Vườn {i + 1}");
        if (gardens.Count > 0)
            await _gardens.UpdateManyAsync(gardens);

        // Consent: rút tất cả còn hiệu lực.
        // Mọi bản ghi consent: rút nếu còn hiệu lực (Withdraw tự bỏ qua bản đã rút), xoá EvidenceNote.
        var consents = await AsyncExecuter.ToListAsync(
            (await _consents.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var c in consents)
        {
            if (c.WithdrawnAt == null)
                c.Withdraw(now, ConsentCollectedVia.InApp, CurrentUser.Id);
            c.ClearEvidenceNote();
            // Repo không có chỗ nào ghi tệp bằng chứng (EvidenceBlobName chỉ là chuỗi client gửi lên, không qua IFarmerMediaStore),
            // nên chỉ bỏ tham chiếu, không có tệp để xoá.
            c.ClearEvidenceBlobName();
        }
        if (consents.Count > 0)
            await _consents.UpdateManyAsync(consents);
        var consentKeys = consents.Select(x => (x.Purpose, x.Channel)).Distinct().ToList();

        // Tài khoản ngân hàng: che số TK (giữ 4 số cuối), thay tên chủ TK, ngừng dùng.
        var bankAccounts = await AsyncExecuter.ToListAsync(
            (await _bankAccounts.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var b in bankAccounts)
            b.Anonymize(Farmer.AnonymizedFullName);
        if (bankAccounts.Count > 0)
            await _bankAccounts.UpdateManyAsync(bankAccounts);

        // Lệnh trả tiền: huỷ lệnh còn chờ; mọi lệnh đều đổi ảnh chụp tài khoản. Số tiền và trạng thái khác giữ nguyên.
        var intents = await AsyncExecuter.ToListAsync(
            (await _paymentIntents.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var i in intents)
        {
            if (i.Status == PaymentIntentStatus.Pending)
                i.Cancel();
            i.AnonymizeAccountSnapshot(Farmer.AnonymizedFullName);
        }
        if (intents.Count > 0)
            await _paymentIntents.UpdateManyAsync(intents);

        // Link: thu hồi hết.
        var links = await AsyncExecuter.ToListAsync(
            (await _links.GetQueryableAsync()).Where(x => x.FarmerId == farmerId && x.RevokedAt == null));
        foreach (var l in links)
            l.Revoke(now, CurrentUser.Id, "DataSubjectAnonymize");
        if (links.Count > 0)
            await _links.UpdateManyAsync(links);

        // Nhật ký truy cập link: xoá IP hash và user agent, giữ thời điểm + kết quả để kiểm toán.
        var allLinkIds = (await _links.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).Select(x => x.Id);
        var linkLogs = await AsyncExecuter.ToListAsync(
            (await _linkLogs.GetQueryableAsync())
            .Where(x => x.LinkId != null && allLinkIds.Contains(x.LinkId.Value) && (x.IpHash != null || x.UserAgent != null)));
        foreach (var log in linkLogs)
            log.Scrub();
        if (linkLogs.Count > 0)
            await _linkLogs.UpdateManyAsync(linkLogs);

        // Tin đang xếp hàng: huỷ, xoá payload (có thể chứa tên, URL kèm token).
        // Mọi outbox của nông dân (kể cả đã gửi): xoá payload nhạy cảm và thông tin người nhận.
        var messages = await AsyncExecuter.ToListAsync(
            (await _outbox.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var m in messages)
        {
            if (m.Status == NotificationStatus.Pending)
                m.Cancel(NotificationFailureKind.None, "DataSubjectAnonymize");
            m.ScrubPayload();
            m.AnonymizeRecipient();
        }
        if (messages.Count > 0)
            await _outbox.UpdateManyAsync(messages);

        // Nhật ký canh tác: xoá tệp (sau khi commit), xoá bản ghi tệp, xoá chữ trong ghi chú rồi xoá mềm bản ghi.
        var attachments = await AsyncExecuter.ToListAsync(
            (await _diaryAttachments.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        var storageKeys = attachments.Select(x => x.StorageKey).ToList();
        if (attachments.Count > 0)
            await _diaryAttachments.DeleteManyAsync(attachments);
        var entries = await AsyncExecuter.ToListAsync(
            (await _diaryEntries.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var e in entries)
            e.Scrub();
        if (entries.Count > 0)
        {
            await _diaryEntries.UpdateManyAsync(entries);
            await _diaryEntries.DeleteManyAsync(entries);
        }

        // Khiếu nại: xoá lời nhập tự do của nông dân, giữ số tiền/trạng thái/kết quả.
        var disputes = await AsyncExecuter.ToListAsync(
            (await _disputes.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var d in disputes)
            d.ClearFarmerNote();
        if (disputes.Count > 0)
            await _disputes.UpdateManyAsync(disputes);

        // Nhật ký khiếu nại: chỉ xoá ghi chú của sự kiện do nông dân tạo (vd lý do mở lại). Ghi chú của nhân viên giữ nguyên.
        var disputeIds = disputes.Select(x => x.Id).ToList();
        if (disputeIds.Count > 0)
        {
            var disputeEvents = await AsyncExecuter.ToListAsync(
                (await _disputeEvents.GetQueryableAsync())
                .Where(x => disputeIds.Contains(x.DisputeId) && x.ActorType == DisputeActorType.Farmer && x.Note != null));
            foreach (var e in disputeEvents)
                e.ClearNote();
            if (disputeEvents.Count > 0)
                await _disputeEvents.UpdateManyAsync(disputeEvents);
        }

        // Giá hẹn: xoá ghi chú, lý do từ chối/huỷ và hash IP; giữ giá, ngày, trạng thái.
        var commitments = await AsyncExecuter.ToListAsync(
            (await _commitments.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var c in commitments)
            c.Scrub();
        if (commitments.Count > 0)
            await _commitments.UpdateManyAsync(commitments);

        // Dự báo thu hoạch: xoá ghi chú và hash IP; giữ ngày, sản lượng, trạng thái.
        var forecasts = await AsyncExecuter.ToListAsync(
            (await _forecasts.GetQueryableAsync()).Where(x => x.FarmerId == farmerId));
        foreach (var f in forecasts)
            f.Scrub();
        if (forecasts.Count > 0)
            await _forecasts.UpdateManyAsync(forecasts);

        // Bảng kê mua hàng: dòng chụp tên/địa chỉ người bán lúc tạo, tra theo đơn của farmer (kể cả đơn đã xoá mềm).
        // Giữ số lượng, giá, tiền để đối soát thuế.
        var farmerOrderIds = (await _orders.GetQueryableAsync()).Where(x => x.FarmerId == farmerId).Select(x => x.Id);
        var statementLines = await AsyncExecuter.ToListAsync(
            (await _statementLines.GetQueryableAsync()).Where(x => farmerOrderIds.Contains(x.PurchaseOrderId)));
        foreach (var line in statementLines)
            line.AnonymizeSeller(Farmer.AnonymizedFullName);
        if (statementLines.Count > 0)
            await _statementLines.UpdateManyAsync(statementLines);

        // Bản sao sổ giao dịch: giữ bản ghi (bằng chứng đã phát hành), chỉ thu hồi các bản còn hiệu lực.
        var issues = await AsyncExecuter.ToListAsync(
            (await _creditIssues.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId && x.RevokedAt == null && x.ExpiresAt > now));
        foreach (var issue in issues)
            issue.Revoke(now, CreditStatementRevokeReasonOnAnonymize);
        if (issues.Count > 0)
            await _creditIssues.UpdateManyAsync(issues);

        await _requests.InsertAsync(new DataSubjectRequest(
            GuidGenerator.Create(), CurrentTenant.Id, farmerId, DataSubjectRequestType.Anonymize, CurrentUser.Id, now, input.Reason));

        var tenantId = CurrentTenant.Id;
        await InvalidateCachesAsync(tenantId, farmerId, gardenIds, consentKeys);

        // Sau khi commit: xoá cache lần nữa (request khác có thể ghi lại giá trị cũ) và xoá tệp.
        // Xoá tệp sau commit để khi rollback, DB không trỏ vào tệp đã mất.
        async Task AfterCommitAsync()
        {
            await InvalidateCachesAsync(tenantId, farmerId, gardenIds, consentKeys);
            foreach (var key in storageKeys)
                await _mediaStore.DeleteAsync(key);
        }

        if (UnitOfWorkManager.Current != null)
            UnitOfWorkManager.Current.OnCompleted(AfterCommitAsync);
        else
            await AfterCommitAsync();

        Logger.LogInformation("DataSubjectAnonymize: farmerId={FarmerId}", farmerId);
    }

    private async Task InvalidateCachesAsync(
        Guid? tenantId, Guid farmerId, List<Guid> gardenIds, List<(ConsentPurpose Purpose, ConsentChannel Channel)> consentKeys)
    {
        await _redis.KeyDeleteAsync(RedisKeys.Farmer(tenantId, farmerId));
        await _redis.HashDeleteAsync(RedisKeys.FarmerList(tenantId), farmerId.ToString());
        await _redis.KeyDeleteAsync(RedisKeys.FarmerGardenList(tenantId, farmerId));
        foreach (var gardenId in gardenIds)
            await _redis.KeyDeleteAsync(RedisKeys.FarmerGarden(tenantId, gardenId));
        foreach (var (purpose, channel) in consentKeys)
            await _consentCache.InvalidateAsync(tenantId, farmerId, purpose, channel);
    }

    private async Task<Farmer> GetFarmerAsync(Guid farmerId)
    {
        var query = (await _farmers.GetQueryableAsync()).Where(x => x.Id == farmerId);
        return await AsyncExecuter.FirstOrDefaultAsync(query)
            ?? throw new EntityNotFoundException(typeof(Farmer), farmerId);
    }
}
