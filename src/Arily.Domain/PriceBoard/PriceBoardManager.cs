using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Uow;

namespace Arily.PriceBoard;

/// <summary>
/// Đăng và tra bảng giá niêm yết (P1-05). Ngày tính theo giờ Việt Nam (UTC+7) từ IClock.
/// Khoá theo tenant + product trong suốt UoW để 2 người đăng cùng lúc không tạo trùng Version.
/// </summary>
public class PriceBoardManager : DomainService
{
    public const int MaxHistoryDays = 92;
    public const decimal LargeChangeRatio = 0.5m;

    private static readonly TimeSpan VnOffset = TimeSpan.FromHours(7);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly IRepository<PriceBoardEntry, Guid> _repository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly Volo.Abp.EventBus.Local.ILocalEventBus _localEventBus;

    public PriceBoardManager(
        IRepository<PriceBoardEntry, Guid> repository,
        IRepository<Product, Guid> productRepository,
        IAbpDistributedLock distributedLock,
        Volo.Abp.EventBus.Local.ILocalEventBus localEventBus)
    {
        _localEventBus = localEventBus;
        _repository = repository;
        _productRepository = productRepository;
        _distributedLock = distributedLock;
    }

    /// <summary>Ngày Việt Nam của một thời điểm UTC (23:30 UTC thuộc ngày hôm sau).</summary>
    public static DateOnly ToVnDate(DateTime utc)
    {
        var u = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return DateOnly.FromDateTime(u + VnOffset);
    }

    /// <summary>Clock.Now có thể là giờ máy (Kind Unspecified, không cấu hình AbpClockOptions) → đổi về UTC trước.</summary>
    public DateOnly TodayVn() => ToVnDate(Clock.Now.ToUniversalTime());

    public async Task<PriceBoardEntry> PublishAsync(
        Guid productId,
        string? grade,
        decimal pricePerKg,
        string? note,
        int? sessionNo,
        Guid clientRequestId,
        bool confirmLargeChange)
    {
        await AcquireProductLockAsync(productId);

        // Idempotent: cùng ClientRequestId thì trả bản cũ.
        var existingQuery = (await _repository.GetQueryableAsync()).Where(x => x.ClientRequestId == clientRequestId);
        var existing = await AsyncExecuter.FirstOrDefaultAsync(existingQuery);
        if (existing != null)
        {
            if (existing.ProductId != productId)
                throw new BusinessException(ArilyDomainErrorCodes.PriceBoardClientRequestConflict);
            return existing;
        }

        var normalizedGrade = PriceBoardEntry.NormalizeGrade(grade);
        if (normalizedGrade.Length > PriceBoardEntry.GradeMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardGradeTooLong);

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote != null && trimmedNote.Length > PriceBoardEntry.NoteMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardNoteTooLong);

        var session = sessionNo ?? PriceBoardEntry.DefaultSessionNo;
        if (session < 1)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardSessionNoInvalid);

        if (pricePerKg <= 0 || pricePerKg > PriceBoardEntry.MaxPricePerKg)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardPriceOutOfRange);
        pricePerKg = Math.Round(pricePerKg, 0, MidpointRounding.AwayFromZero);

        // Product query đã lọc theo tenant hiện tại (IMultiTenant) → khác tenant coi như không tồn tại.
        var productQuery = (await _productRepository.GetQueryableAsync()).Where(x => x.Id == productId);
        if (!await AsyncExecuter.AnyAsync(productQuery))
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardProductNotFound);

        var date = TodayVn();
        var previousQuery = (await _repository.GetQueryableAsync())
            .Where(x => x.ProductId == productId && x.EffectiveDate == date
                        && x.SessionNo == session && x.Grade == normalizedGrade)
            .OrderByDescending(x => x.Version);
        var previous = await AsyncExecuter.FirstOrDefaultAsync(previousQuery);

        // Mốc so sánh 50%: bản cùng ngày/phiên/hạng; nếu chưa có thì lấy bản mới nhất của ngày gần nhất trước hôm nay
        // (cùng sản phẩm + hạng, mọi phiên). Chỉ để so sánh, không dùng làm SupersedesId/Version.
        var baseline = previous;
        if (baseline == null)
        {
            var earlierQuery = (await _repository.GetQueryableAsync())
                .Where(x => x.ProductId == productId && x.Grade == normalizedGrade && x.EffectiveDate < date)
                .OrderByDescending(x => x.EffectiveDate)
                .ThenByDescending(x => x.SessionNo)
                .ThenByDescending(x => x.Version);
            baseline = await AsyncExecuter.FirstOrDefaultAsync(earlierQuery);
        }

        if (baseline != null && !confirmLargeChange
            && Math.Abs(pricePerKg - baseline.UnitPricePerKg) / baseline.UnitPricePerKg > LargeChangeRatio)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardLargeChangeNeedsConfirm);

        var entry = PriceBoardEntry.Create(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            productId,
            date,
            session,
            normalizedGrade,
            pricePerKg,
            trimmedNote,
            (previous?.Version ?? 0) + 1,
            previous?.Id,
            Clock.Now,
            clientRequestId);

        await _repository.InsertAsync(entry, autoSave: true);

        await _localEventBus.PublishAsync(new PriceBoardPublishedEto
        {
            TenantId = CurrentTenant.Id,
            ProductId = productId,
            EntryId = entry.Id,
            EffectiveDate = date,
            Grade = normalizedGrade,
            UnitPricePerKg = pricePerKg,
            Version = entry.Version,
            SupersedesId = entry.SupersedesId
        });

        return entry;
    }

    /// <summary>Mỗi khoá (Session, Grade) của 1 sản phẩm trong 1 ngày: lấy bản Version lớn nhất.</summary>
    public async Task<List<PriceBoardEntry>> GetEffectiveOnDateAsync(Guid productId, DateOnly date)
    {
        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.ProductId == productId && x.EffectiveDate == date);
        var items = await AsyncExecuter.ToListAsync(query);
        return LatestPerKey(items)
            .OrderBy(x => x.SessionNo).ThenBy(x => x.Grade)
            .ToList();
    }

    /// <summary>Mỗi ngày trong khoảng, mỗi khoá lấy bản cuối. Tối đa <see cref="MaxHistoryDays"/> ngày.</summary>
    public async Task<List<PriceBoardEntry>> GetHistoryAsync(Guid productId, DateOnly from, DateOnly to)
    {
        if (to < from)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardInvalidRange);
        if (to.DayNumber - from.DayNumber + 1 > MaxHistoryDays)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardHistoryRangeTooLong);

        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.ProductId == productId && x.EffectiveDate >= from && x.EffectiveDate <= to);
        var items = await AsyncExecuter.ToListAsync(query);
        return LatestPerKey(items)
            .OrderBy(x => x.EffectiveDate).ThenBy(x => x.SessionNo).ThenBy(x => x.Grade)
            .ToList();
    }

    /// <summary>Chuỗi các lần sửa của khoá chứa bản <paramref name="id"/>, Version tăng dần.</summary>
    public async Task<List<PriceBoardEntry>> GetVersionsAsync(Guid id)
    {
        var entryQuery = (await _repository.GetQueryableAsync()).Where(x => x.Id == id);
        var entry = await AsyncExecuter.FirstOrDefaultAsync(entryQuery)
            ?? throw new Volo.Abp.Domain.Entities.EntityNotFoundException(typeof(PriceBoardEntry), id);

        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.ProductId == entry.ProductId && x.EffectiveDate == entry.EffectiveDate
                        && x.SessionNo == entry.SessionNo && x.Grade == entry.Grade)
            .OrderBy(x => x.Version);
        return await AsyncExecuter.ToListAsync(query);
    }

    /// <summary>
    /// Giá niêm yết hiệu lực của hạng (null = không hạng) tại thời điểm <paramref name="at"/> (UTC).
    /// Lấy phiên lớn nhất của ngày VN đó, trong phiên lấy Version lớn nhất. Không có thì null.
    /// </summary>
    public async Task<decimal?> GetReferencePriceAsync(Guid productId, string? grade, DateTime at)
    {
        var date = ToVnDate(at);
        var normalizedGrade = PriceBoardEntry.NormalizeGrade(grade);
        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.ProductId == productId && x.EffectiveDate == date && x.Grade == normalizedGrade)
            .OrderByDescending(x => x.SessionNo).ThenByDescending(x => x.Version);
        var entry = await AsyncExecuter.FirstOrDefaultAsync(query);
        return entry?.UnitPricePerKg;
    }

    /// <summary>
    /// Giá niêm yết hiệu lực theo (sản phẩm, ngày VN, hạng) cho nhiều sản phẩm/ngày trong 1 query.
    /// Hạng rỗng = giá chung của sản phẩm. Mỗi khoá lấy phiên lớn nhất, trong phiên lấy Version lớn nhất
    /// (cùng quy tắc với <see cref="GetReferencePriceAsync"/>).
    /// </summary>
    public async Task<Dictionary<(Guid ProductId, DateOnly Date, string Grade), decimal>> GetReferencePricesAsync(
        IReadOnlyCollection<Guid> productIds, IReadOnlyCollection<DateOnly> dates)
    {
        var result = new Dictionary<(Guid, DateOnly, string), decimal>();
        if (productIds.Count == 0 || dates.Count == 0)
            return result;

        var query = (await _repository.GetQueryableAsync())
            .Where(x => productIds.Contains(x.ProductId) && dates.Contains(x.EffectiveDate));
        var items = await AsyncExecuter.ToListAsync(query);
        foreach (var g in items.GroupBy(x => (x.ProductId, x.EffectiveDate, x.Grade)))
        {
            var best = g.OrderByDescending(x => x.SessionNo).ThenByDescending(x => x.Version).First();
            result[g.Key] = best.UnitPricePerKg;
        }

        return result;
    }

    private static IEnumerable<PriceBoardEntry> LatestPerKey(IEnumerable<PriceBoardEntry> items) =>
        items
            .GroupBy(x => (x.ProductId, x.EffectiveDate, x.SessionNo, x.Grade))
            .Select(g => g.OrderByDescending(x => x.Version).First());

    private async Task AcquireProductLockAsync(Guid productId)
    {
        var key = $"PriceBoard:{CurrentTenant.Id}:{productId}";
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;
        if (uow != null && uow.Items.ContainsKey(key))
            return;

        var handle = await _distributedLock.TryAcquireAsync(key, LockTimeout);
        if (handle == null)
            throw new BusinessException(ArilyDomainErrorCodes.PriceBoardBusy);

        if (uow == null)
        {
            await handle.DisposeAsync();
            return;
        }

        uow.Items[key] = handle;
        uow.Disposed += (_, _) => handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
