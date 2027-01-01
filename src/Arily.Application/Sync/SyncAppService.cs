using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Collection.PurchaseAdvances;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Crm.Farmers;
using Arily.Enums;
using Arily.Finance;
using Arily.Finance.FarmerPayments;
using Arily.Permissions;
using Arily.PriceBoard;
using Arily.Privacy;
using Arily.Scales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Validation;

namespace Arily.Sync;

/// <summary>
/// Đồng bộ offline cho app thương lái (P2-01).
/// Push: mỗi item chạy trong một unit of work riêng, tái dùng service tạo phiếu sẵn có (idempotent theo ClientRequestId).
/// Pull: delta dữ liệu tham chiếu + tombstone, phân trang ổn định theo (thời điểm, loại, Id).
/// </summary>
[Authorize]
public class SyncAppService : ArilyAppService, ISyncAppService
{
    private static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IWeighingTicketAppService _weighingTicketAppService;
    private readonly IPurchaseAdvanceAppService _purchaseAdvanceAppService;
    private readonly IFarmerPaymentAppService _farmerPaymentAppService;
    private readonly IFarmerAppService _farmerAppService;
    private readonly IRepository<FarmerPayment, Guid> _farmerPaymentRepository;
    private readonly IRepository<WeighingTicket, Guid> _weighingTicketRepository;
    private readonly IRepository<PurchaseAdvance, Guid> _purchaseAdvanceRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<UnitOfMeasure, Guid> _unitRepository;
    private readonly IRepository<Scale, Guid> _scaleRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<PriceBoardEntry, Guid> _priceRepository;
    private const int FirstPullOrderDays = 30;
    private readonly PriceBoardManager _priceBoardManager;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ILogger<SyncAppService> _logger;
    private readonly IConfiguration _configuration;

    public SyncAppService(
        IWeighingTicketAppService weighingTicketAppService,
        IPurchaseAdvanceAppService purchaseAdvanceAppService,
        IFarmerPaymentAppService farmerPaymentAppService,
        IFarmerAppService farmerAppService,
        IRepository<FarmerPayment, Guid> farmerPaymentRepository,
        IRepository<WeighingTicket, Guid> weighingTicketRepository,
        IRepository<PurchaseAdvance, Guid> purchaseAdvanceRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<Product, Guid> productRepository,
        IRepository<UnitOfMeasure, Guid> unitRepository,
        IRepository<Scale, Guid> scaleRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        IRepository<PriceBoardEntry, Guid> priceRepository,
        PriceBoardManager priceBoardManager,
        IUnitOfWorkManager unitOfWorkManager,
        ILogger<SyncAppService> logger,
        IConfiguration configuration)
    {
        _configuration = configuration;
        _weighingTicketAppService = weighingTicketAppService;
        _purchaseAdvanceAppService = purchaseAdvanceAppService;
        _farmerPaymentAppService = farmerPaymentAppService;
        _farmerAppService = farmerAppService;
        _farmerPaymentRepository = farmerPaymentRepository;
        _weighingTicketRepository = weighingTicketRepository;
        _purchaseAdvanceRepository = purchaseAdvanceRepository;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _unitRepository = unitRepository;
        _scaleRepository = scaleRepository;
        _orderRepository = orderRepository;
        _priceRepository = priceRepository;
        _priceBoardManager = priceBoardManager;
        _unitOfWorkManager = unitOfWorkManager;
        _logger = logger;
    }

    // ------------------------------------------------------------------ push

    public virtual async Task<SyncPushResultDto> PushAsync(SyncPushInput input)
    {
        var items = input?.Items;
        if (items == null || items.Count == 0)
            throw new BusinessException(ArilyDomainErrorCodes.SyncBatchEmpty);
        if (items.Count > SyncLimits.MaxPushItems)
            throw new BusinessException(ArilyDomainErrorCodes.SyncBatchTooLarge);

        // Item Farmer xử lý trước các loại khác (W-11); kết quả vẫn trả theo đúng thứ tự gửi.
        var results = new SyncPushItemResultDto[items.Count];
        var order = Enumerable.Range(0, items.Count)
            .OrderBy(i => items[i]?.Type == SyncItemTypes.Farmer ? 0 : 1)
            .ThenBy(i => i);
        foreach (var i in order)
            results[i] = await PushItemAsync(items[i]);

        var result = new SyncPushResultDto();
        result.Results.AddRange(results);
        return result;
    }

    private async Task<SyncPushItemResultDto> PushItemAsync(SyncPushItemDto? item)
    {
        var result = new SyncPushItemResultDto
        {
            ClientRequestId = item?.ClientRequestId,
            Type = item?.Type,
            Status = SyncPushStatus.Rejected
        };

        try
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true);
            await ProcessItemAsync(item, result);
            await uow.CompleteAsync();
            return result;
        }
        catch (Exception ex)
        {
            // Cùng ClientRequestId đến song song: unique index chặn bản thứ hai → coi là Duplicate
            // nếu nội dung khớp; khác nội dung (hoặc chính lỗi xung đột) → Rejected.
            if (IsValidItem(item) && !IsConflict(ex))
            {
                var existingId = await TryFindExistingIdAsync(item!);
                if (existingId != null)
                {
                    bool same;
                    try
                    {
                        same = await IsSameContentAsync(item!, existingId.Value);
                    }
                    catch (BusinessException payloadEx)
                    {
                        return Reject(result, payloadEx);
                    }

                    if (!same)
                        return Reject(result, new BusinessException(ArilyDomainErrorCodes.SyncClientRequestConflict));

                    Duplicate(result, existingId.Value);
                    await TryFillDuplicateCashFlagAsync(item!, result);
                    return result;
                }
            }

            return Reject(result, ex);
        }
    }

    private async Task ProcessItemAsync(SyncPushItemDto? item, SyncPushItemResultDto result)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.ClientRequestId)
            || item.ClientRequestId.Length > SyncLimits.MaxClientRequestIdLength)
            throw new BusinessException(ArilyDomainErrorCodes.SyncClientRequestIdRequired);

        if (!IsKnownType(item.Type))
            throw new BusinessException(ArilyDomainErrorCodes.SyncItemTypeInvalid);

        var permission = item.Type switch
        {
            SyncItemTypes.WeighingTicket => ArilyPermissions.WeighingTickets.Create,
            SyncItemTypes.FarmerPayment => ArilyPermissions.FarmerPayments.Create,
            SyncItemTypes.Farmer => ArilyPermissions.Farmers.Create,
            _ => ArilyPermissions.PurchaseAdvances.Create
        };
        if (!await AuthorizationService.IsGrantedAsync(permission))
            throw new BusinessException(ArilyDomainErrorCodes.SyncNotAllowed);

        var existingId = await TryFindExistingIdAsync(item);
        if (existingId != null)
        {
            if (!await IsSameContentAsync(item, existingId.Value))
                throw new BusinessException(ArilyDomainErrorCodes.SyncClientRequestConflict);
            Duplicate(result, existingId.Value);
            await TryFillDuplicateCashFlagAsync(item, result);
            return;
        }

        if (item.Type == SyncItemTypes.WeighingTicket)
        {
            var dto = ReadPayload<CreateWeighingTicketDto>(item);
            dto.ClientRequestId = item.ClientRequestId;
            var created = await _weighingTicketAppService.CreateAsync(dto);
            MarkCreated(result, created.Id);
        }
        else if (item.Type == SyncItemTypes.Farmer)
        {
            var dto = ReadPayload<CreateUpdateFarmerDto>(item);
            dto.ClientRequestId = item.ClientRequestId;
            var created = await _farmerAppService.CreateAsync(dto);
            MarkCreated(result, created.Id);
        }
        else if (item.Type == SyncItemTypes.FarmerPayment)
        {
            var dto = ReadPayload<CreateFarmerPaymentDto>(item);
            dto.ClientRequestId = item.ClientRequestId;
            var created = await _farmerPaymentAppService.CreateAsync(dto);
            MarkCreated(result, created.Id);
            result.CashOverNonCashThreshold = created.CashOverNonCashThreshold;
        }
        else
        {
            var dto = ReadPayload<CreatePurchaseAdvanceDto>(item);
            dto.ClientRequestId = item.ClientRequestId;
            var created = await _purchaseAdvanceAppService.CreateAsync(dto);
            MarkCreated(result, created.Id);
            result.CashOverNonCashThreshold = created.CashOverNonCashThreshold;
        }
    }

    private static T ReadPayload<T>(SyncPushItemDto item) where T : class
    {
        if (item.Payload.ValueKind != JsonValueKind.Object)
            throw new BusinessException(ArilyDomainErrorCodes.SyncPayloadInvalid);

        try
        {
            return item.Payload.Deserialize<T>(PayloadJsonOptions)
                   ?? throw new BusinessException(ArilyDomainErrorCodes.SyncPayloadInvalid);
        }
        catch (JsonException)
        {
            throw new BusinessException(ArilyDomainErrorCodes.SyncPayloadInvalid);
        }
    }

    private static bool IsValidItem(SyncPushItemDto? item) =>
        item != null
        && !string.IsNullOrWhiteSpace(item.ClientRequestId)
        && item.ClientRequestId.Length <= SyncLimits.MaxClientRequestIdLength
        && IsKnownType(item.Type);

    private static bool IsKnownType(string? type) =>
        type == SyncItemTypes.WeighingTicket
        || type == SyncItemTypes.PurchaseAdvance
        || type == SyncItemTypes.FarmerPayment
        || type == SyncItemTypes.Farmer;

    private async Task<Guid?> TryFindExistingIdAsync(SyncPushItemDto item)
    {
        var requestId = item.ClientRequestId;
        if (item.Type == SyncItemTypes.WeighingTicket)
        {
            var query = (await _weighingTicketRepository.GetQueryableAsync())
                .Where(x => x.ClientRequestId == requestId)
                .Select(x => (Guid?)x.Id);
            return await AsyncExecuter.FirstOrDefaultAsync(query);
        }

        if (item.Type == SyncItemTypes.FarmerPayment)
        {
            var paymentQuery = (await _farmerPaymentRepository.GetQueryableAsync())
                .Where(x => x.ClientRequestId == requestId)
                .Select(x => (Guid?)x.Id);
            return await AsyncExecuter.FirstOrDefaultAsync(paymentQuery);
        }

        if (item.Type == SyncItemTypes.Farmer)
        {
            var farmerQuery = (await _farmerRepository.GetQueryableAsync())
                .Where(x => x.ClientRequestId == requestId)
                .Select(x => (Guid?)x.Id);
            return await AsyncExecuter.FirstOrDefaultAsync(farmerQuery);
        }

        var advanceQuery = (await _purchaseAdvanceRepository.GetQueryableAsync())
            .Where(x => x.ClientRequestId == requestId)
            .Select(x => (Guid?)x.Id);
        return await AsyncExecuter.FirstOrDefaultAsync(advanceQuery);
    }

    private static bool IsConflict(Exception ex) =>
        ex is BusinessException be
        && (be.Code == ArilyDomainErrorCodes.SyncClientRequestConflict
            || be.Code == ArilyDomainErrorCodes.FarmerPaymentClientRequestConflict);

    /// <summary>
    /// So nội dung chính của bản gửi lặp với bản ghi đã có cùng ClientRequestId: app dùng lại requestId
    /// cho chứng từ khác thì phải báo lỗi, không được coi là Duplicate (mất chứng từ mà app tưởng đã lên).
    /// </summary>
    private async Task<bool> IsSameContentAsync(SyncPushItemDto item, Guid existingId)
    {
        if (item.Type == SyncItemTypes.WeighingTicket)
        {
            var dto = ReadPayload<CreateWeighingTicketDto>(item);
            var ticket = await _weighingTicketRepository.GetAsync(existingId);
            return ticket.PurchaseOrderId == dto.PurchaseOrderId
                   && string.Equals(ticket.TicketNo, dto.TicketNo, StringComparison.Ordinal);
        }

        if (item.Type == SyncItemTypes.FarmerPayment)
        {
            var dto = ReadPayload<CreateFarmerPaymentDto>(item);
            var payment = await _farmerPaymentRepository.GetAsync(existingId);
            return payment.FarmerId == dto.FarmerId
                   && payment.Amount == VndMoney.Round(dto.Amount)
                   && payment.PurchaseOrderId == dto.PurchaseOrderId
                   && payment.PaymentMethod == dto.PaymentMethod;
        }

        if (item.Type == SyncItemTypes.Farmer)
        {
            // SĐT lưu mã hoá nên chỉ so họ tên.
            var dto = ReadPayload<CreateUpdateFarmerDto>(item);
            var farmer = await _farmerRepository.GetAsync(existingId);
            return string.Equals(farmer.FullName?.Trim(), dto.FullName?.Trim(), StringComparison.Ordinal);
        }

        var advanceDto = ReadPayload<CreatePurchaseAdvanceDto>(item);
        var advance = await _purchaseAdvanceRepository.GetAsync(existingId);
        return advance.FarmerId == advanceDto.FarmerId
               && advance.PurchaseOrderId == advanceDto.PurchaseOrderId
               && advance.Amount == VndMoney.Round(advanceDto.Amount);
    }

    /// <summary>Bản gửi lặp của tạm ứng: trả lại cờ tiền mặt như lần tạo đầu để app không mất cảnh báo khi mất mạng giữa chừng.</summary>
    private async Task TryFillDuplicateCashFlagAsync(SyncPushItemDto item, SyncPushItemResultDto result)
    {
        if (item.Type != SyncItemTypes.PurchaseAdvance || result.ServerId == null)
            return;
        try
        {
            var existing = await _purchaseAdvanceAppService.GetAsync(result.ServerId.Value);
            result.CashOverNonCashThreshold = existing.CashOverNonCashThreshold;
        }
        catch (Exception)
        {
            // Cờ chỉ là cảnh báo; đọc lỗi thì giữ false, không đổi trạng thái Duplicate.
        }
    }

    private static void MarkCreated(SyncPushItemResultDto result, Guid id)
    {
        result.Status = SyncPushStatus.Created;
        result.ServerId = id;
    }

    private static SyncPushItemResultDto Duplicate(SyncPushItemResultDto result, Guid id)
    {
        result.Status = SyncPushStatus.Duplicate;
        result.ServerId = id;
        result.ErrorCode = null;
        result.ErrorMessage = null;
        return result;
    }

    private SyncPushItemResultDto Reject(SyncPushItemResultDto result, Exception ex)
    {
        result.Status = SyncPushStatus.Rejected;
        result.ServerId = null;

        switch (ex)
        {
            case BusinessException be:
                result.ErrorCode = be.Code;
                result.ErrorMessage = LocalizeBusinessMessage(be);
                break;
            case AbpValidationException ave:
                result.ErrorCode = "Arily:Sync:ValidationFailed";
                var details = ave.ValidationErrors
                    .Where(e => !string.IsNullOrWhiteSpace(e.ErrorMessage))
                    .Select(e => e.ErrorMessage!)
                    .Distinct()
                    .ToList();
                result.ErrorMessage = details.Count > 0 ? string.Join(" ", details) : ave.Message;
                break;
            case EntityNotFoundException:
                result.ErrorCode = "Arily:Sync:EntityNotFound";
                result.ErrorMessage = ex.Message;
                break;
            default:
                // Không đưa nội dung exception (có thể chứa dữ liệu nhạy cảm) ra ngoài.
                _logger.LogError(ex, "Sync push item failed: type={Type} clientRequestId={ClientRequestId}",
                    result.Type, result.ClientRequestId);
                result.ErrorCode = ArilyDomainErrorCodes.SyncItemFailed;
                result.ErrorMessage = L[ArilyDomainErrorCodes.SyncItemFailed];
                break;
        }

        return result;
    }

    private string LocalizeBusinessMessage(BusinessException ex)
    {
        if (string.IsNullOrWhiteSpace(ex.Code))
            return ex.Message;

        var localized = L[ex.Code];
        if (localized.ResourceNotFound)
            return ex.Message;

        var text = localized.Value;
        foreach (var data in ex.Data.Keys.OfType<string>())
            text = text.Replace("{" + data + "}", Convert.ToString(ex.Data[data]) ?? string.Empty);
        return text;
    }

    // ------------------------------------------------------------------ pull

    private sealed record PullEntry(string Type, Guid Id, DateTime Time, Action<SyncPullResultDto> Apply);

    public virtual async Task<SyncPullResultDto> PullAsync(SyncPullInput input)
    {
        var take = input?.Take ?? SyncLimits.DefaultPullTake;
        if (take < 1 || take > SyncLimits.MaxPullTake)
            throw new BusinessException(ArilyDomainErrorCodes.SyncPullTakeInvalid);

        // Lấy mốc TRƯỚC khi đọc: thay đổi xảy ra trong lúc đọc sẽ được kéo lại ở lần sau.
        var serverTime = Clock.Now.ToUniversalTime();
        DateTime? since = input?.Since == null ? null : Clock.Normalize(input.Since.Value).ToUniversalTime();
        var limit = take + 1;

        var result = new SyncPullResultDto
        {
            ServerTime = serverTime,
            NonCashThresholdVnd = CashPaymentWarning.ReadThreshold(_configuration)
        };
        var entries = new List<PullEntry>();

        if (await IsGrantedAsync(ArilyPermissions.Farmers.Default, "Farmer", result))
        {
            foreach (var x in await ChangedAsync(_farmerRepository, since, limit))
            {
                var f = x;
                entries.Add(new PullEntry("Farmer", f.Id, ChangeTime(f), r => r.Farmers.Add(new SyncFarmerDto
                {
                    Id = f.Id,
                    FullName = f.FullName,
                    MaskedPhone = PiiMasker.MaskPhone(f.PhoneNumber) ?? string.Empty,
                    IsActive = f.Status == FarmerStatus.Active
                })));
            }

            await AddTombstonesAsync(_farmerRepository, "Farmer", since, limit, entries);
        }

        if (await IsGrantedAsync(ArilyPermissions.Products.Default, "Product", result))
        {
            foreach (var x in await ChangedAsync(_productRepository, since, limit))
            {
                var p = x;
                entries.Add(new PullEntry("Product", p.Id, ChangeTime(p), r => r.Products.Add(new SyncProductDto
                {
                    Id = p.Id,
                    Code = p.Code,
                    Name = p.Name,
                    UnitOfMeasureId = p.UnitOfMeasureId,
                    IsActive = p.Status == CommonStatus.Active
                })));
            }

            await AddTombstonesAsync(_productRepository, "Product", since, limit, entries);
        }

        if (await IsGrantedAsync(ArilyPermissions.UnitOfMeasures.Default, "UnitOfMeasure", result))
        {
            foreach (var x in await ChangedAsync(_unitRepository, since, limit))
            {
                var u = x;
                entries.Add(new PullEntry("UnitOfMeasure", u.Id, ChangeTime(u), r => r.Units.Add(new SyncUnitOfMeasureDto
                {
                    Id = u.Id,
                    Code = u.Code,
                    Name = u.Name,
                    IsActive = u.Status == CommonStatus.Active
                })));
            }

            await AddTombstonesAsync(_unitRepository, "UnitOfMeasure", since, limit, entries);
        }

        if (await IsGrantedAsync(ArilyPermissions.Scales.Default, "Scale", result))
        {
            foreach (var x in await ChangedAsync(_scaleRepository, since, limit))
            {
                var s = x;
                entries.Add(new PullEntry("Scale", s.Id, ChangeTime(s), r => r.Scales.Add(new SyncScaleDto
                {
                    Id = s.Id,
                    Code = s.Code,
                    Name = s.Name,
                    MaxCapacityKg = s.MaxCapacityKg,
                    DivisionKg = s.DivisionKg,
                    VerificationExpiresAt = s.VerificationExpiresAt,
                    IsActive = s.IsActive
                })));
            }

            await AddTombstonesAsync(_scaleRepository, "Scale", since, limit, entries);
        }

        if (await IsGrantedAsync(ArilyPermissions.PurchaseOrders.Default, "PurchaseOrder", result))
        {
            foreach (var x in await ChangedOrdersAsync(since, limit))
            {
                var o = x;
                entries.Add(new PullEntry("PurchaseOrder", o.Id, ChangeTime(o), r => r.PurchaseOrders.Add(new SyncPurchaseOrderDto
                {
                    Id = o.Id,
                    OrderNo = o.OrderNo,
                    FarmerId = o.FarmerId,
                    ProductId = o.ProductId,
                    GardenId = o.GardenId,
                    UnitPrice = o.UnitPrice,
                    Status = o.Status.ToString(),
                    PurchaseDate = o.PurchaseDate
                })));
            }

            await AddTombstonesAsync(_orderRepository, "PurchaseOrder", since, limit, entries);
        }

        if (await IsGrantedAsync(ArilyPermissions.PriceBoard.Default, "PriceBoardEntry", result))
        {
            foreach (var x in await TodayPricesAsync(since))
            {
                var e = x;
                entries.Add(new PullEntry("PriceBoardEntry", e.Id, e.CreationTime, r => r.Prices.Add(new SyncPriceDto
                {
                    Id = e.Id,
                    ProductId = e.ProductId,
                    EffectiveDate = e.EffectiveDate,
                    SessionNo = e.SessionNo,
                    Grade = e.Grade,
                    UnitPricePerKg = e.UnitPricePerKg,
                    Version = e.Version,
                    PublishedAt = e.PublishedAt
                })));
            }
        }

        var ordered = entries
            .OrderBy(e => e.Time)
            .ThenBy(e => e.Type, StringComparer.Ordinal)
            .ThenBy(e => e.Id)
            .ToList();

        result.HasMore = ordered.Count > take;
        var page = ordered.Take(take).ToList();
        if (result.HasMore)
        {
            // since là mốc chặt (>): gộp luôn các bản ghi trùng đúng mốc cuối để trang sau không bỏ sót.
            var cutoff = page[^1].Time;
            page.AddRange(ordered.Skip(take).TakeWhile(e => e.Time == cutoff));
            result.HasMore = page.Count < ordered.Count;
        }

        foreach (var entry in page)
            entry.Apply(result);

        result.NextSince = result.HasMore ? page[^1].Time : serverTime;
        return result;
    }

    private async Task<bool> IsGrantedAsync(string permission, string type, SyncPullResultDto result)
    {
        if (await AuthorizationService.IsGrantedAsync(permission))
            return true;
        result.RestrictedTypes.Add(type);
        return false;
    }

    private static DateTime ChangeTime<T>(T entity) where T : FullAuditedAggregateRoot<Guid> =>
        entity.LastModificationTime ?? entity.CreationTime;

    /// <summary>Bản ghi còn sống đã tạo/sửa sau <paramref name="since"/> (mốc chặt), tối đa <paramref name="limit"/>.</summary>
    private async Task<List<T>> ChangedAsync<T>(IRepository<T, Guid> repository, DateTime? since, int limit)
        where T : FullAuditedAggregateRoot<Guid>
    {
        var query = await repository.GetQueryableAsync();
        if (since != null)
        {
            var s = since.Value;
            query = query.Where(x => (x.LastModificationTime ?? x.CreationTime) > s);
        }

        var ordered = query
            .OrderBy(x => x.LastModificationTime ?? x.CreationTime)
            .ThenBy(x => x.Id)
            .Take(limit);
        return await AsyncExecuter.ToListAsync(ordered);
    }

    /// <summary>
    /// Đơn mua đổi sau <paramref name="since"/> (mọi trạng thái). Lần đầu (since = null): chỉ Draft/Confirmed
    /// có PurchaseDate trong 30 ngày gần nhất.
    /// </summary>
    private async Task<List<PurchaseOrder>> ChangedOrdersAsync(DateTime? since, int limit)
    {
        var query = await _orderRepository.GetQueryableAsync();
        if (since != null)
        {
            var s = since.Value;
            query = query.Where(x => (x.LastModificationTime ?? x.CreationTime) > s);
        }
        else
        {
            var from = Clock.Now.ToUniversalTime().AddDays(-FirstPullOrderDays);
            query = query.Where(x => (x.Status == PurchaseOrderStatus.Draft || x.Status == PurchaseOrderStatus.Confirmed)
                                     && x.PurchaseDate >= from);
        }

        var ordered = query
            .OrderBy(x => x.LastModificationTime ?? x.CreationTime)
            .ThenBy(x => x.Id)
            .Take(limit);
        return await AsyncExecuter.ToListAsync(ordered);
    }

    /// <summary>Bản ghi xoá mềm sau <paramref name="since"/>. Lần kéo đầu (since = null) không cần tombstone.</summary>
    private async Task AddTombstonesAsync<T>(
        IRepository<T, Guid> repository, string type, DateTime? since, int limit, List<PullEntry> entries)
        where T : FullAuditedAggregateRoot<Guid>
    {
        if (since == null)
            return;

        var s = since.Value;
        List<(Guid Id, DateTime Time)> deleted;
        using (DataFilter.Disable<ISoftDelete>())
        {
            var query = (await repository.GetQueryableAsync())
                .Where(x => x.IsDeleted && x.DeletionTime != null && x.DeletionTime > s)
                .OrderBy(x => x.DeletionTime)
                .ThenBy(x => x.Id)
                .Take(limit)
                .Select(x => new { x.Id, Time = x.DeletionTime!.Value });
            deleted = (await AsyncExecuter.ToListAsync(query)).Select(x => (x.Id, x.Time)).ToList();
        }

        foreach (var (id, time) in deleted)
        {
            var tombstoneId = id;
            entries.Add(new PullEntry(type + ":deleted", tombstoneId, time,
                r => r.Deleted.Add(new SyncDeletedDto { Type = type, Id = tombstoneId })));
        }
    }

    /// <summary>Giá hôm nay (giờ VN): mỗi khoá (sản phẩm, phiên, hạng) lấy Version lớn nhất, rồi lọc theo thời điểm đăng.</summary>
    private async Task<List<PriceBoardEntry>> TodayPricesAsync(DateTime? since)
    {
        var today = _priceBoardManager.TodayVn();
        var query = (await _priceRepository.GetQueryableAsync()).Where(x => x.EffectiveDate == today);
        var items = await AsyncExecuter.ToListAsync(query);

        return items
            .GroupBy(x => (x.ProductId, x.SessionNo, x.Grade))
            .Select(g => g.OrderByDescending(x => x.Version).First())
            .Where(x => since == null || x.CreationTime > since.Value)
            .ToList();
    }
}
