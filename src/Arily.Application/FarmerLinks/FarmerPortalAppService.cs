using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Privacy;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Arily.FarmerLinks;

/// <summary>
/// Nghiệp vụ của trang ẩn danh /f/{token}. Trả model, controller chỉ render HTML.
/// Không log token, SĐT hay IP gốc.
/// </summary>
[RemoteService(IsEnabled = false)]
public class FarmerPortalAppService : ArilyAppService, IFarmerPortalAppService
{
    public const int PageSize = 20;

    private readonly FarmerAccessLinkManager _linkManager;
    private readonly IRepository<FarmerAccessLink, Guid> _linkRepository;
    private readonly IRepository<FarmerLinkAccessLog, Guid> _logRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IConsentChecker _consentChecker;
    private readonly IpHasher _ipHasher;

    public FarmerPortalAppService(
        FarmerAccessLinkManager linkManager,
        IRepository<FarmerAccessLink, Guid> linkRepository,
        IRepository<FarmerLinkAccessLog, Guid> logRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<FarmerDebtLedger, Guid> ledgerRepository,
        IConsentChecker consentChecker,
        IpHasher ipHasher)
    {
        _linkManager = linkManager;
        _linkRepository = linkRepository;
        _logRepository = logRepository;
        _farmerRepository = farmerRepository;
        _ledgerRepository = ledgerRepository;
        _consentChecker = consentChecker;
        _ipHasher = ipHasher;
    }

    public async Task<FarmerPortalResult> ViewAsync(string? token, string? cursor, string? ip, string? userAgent)
    {
        var ipHash = _ipHasher.Hash(ip);

        // Tra theo hash, không phụ thuộc tenant. Sau đó chuyển sang tenant của link cho phần còn lại.
        var link = await _linkManager.FindBySecretAsync(token);
        if (link == null)
        {
            await LogAsync(null, null, FarmerLinkAccessResult.NotFound, ipHash, userAgent);
            return new FarmerPortalResult { Status = FarmerLinkAccessResult.NotFound };
        }

        using (CurrentTenant.Change(link.TenantId))
        {
            var now = Clock.Now;

            if (link.IsRevoked)
                return await DenyAsync(link, FarmerLinkAccessResult.Revoked, ipHash, userAgent);
            if (link.IsExpiredAt(now))
                return await DenyAsync(link, FarmerLinkAccessResult.Expired, ipHash, userAgent);

            var farmerQuery = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == link.FarmerId);
            var farmer = await AsyncExecuter.FirstOrDefaultAsync(farmerQuery);
            // Nông dân không còn hoạt động hoặc đã bị xoá: coi như link không còn dùng được.
            if (farmer == null || farmer.Status != FarmerStatus.Active)
                return await DenyAsync(link, FarmerLinkAccessResult.Revoked, ipHash, userAgent);

            // Mỗi lần mở đều kiểm lại consent (đã rút thì không xem được dù link còn hạn).
            if (!await _consentChecker.HasConsentAsync(link.FarmerId, ConsentPurpose.DebtView, ConsentChannel.WebLink))
                return await DenyAsync(link, FarmerLinkAccessResult.NoConsent, ipHash, userAgent);

            var model = await BuildModelAsync(farmer, cursor, now);

            await TryRecordAccessAsync(link.Id, now);
            await LogAsync(link.TenantId, link.Id, FarmerLinkAccessResult.Ok, ipHash, userAgent);

            return new FarmerPortalResult { Status = FarmerLinkAccessResult.Ok, Model = model };
        }
    }

    /// <summary>
    /// Đếm lượt truy cập là best-effort: chạy trong UoW riêng, đọc lại link mới nhất và bỏ qua xung đột đồng thời
    /// (2 người cùng mở link) để trang vẫn trả Ok. Không log token.
    /// </summary>
    private async Task TryRecordAccessAsync(Guid linkId, DateTime now)
    {
        try
        {
            using var uow = UnitOfWorkManager.Begin(new AbpUnitOfWorkOptions(), requiresNew: true);
            var query = (await _linkRepository.GetQueryableAsync()).Where(x => x.Id == linkId);
            var fresh = await AsyncExecuter.FirstOrDefaultAsync(query);
            if (fresh != null)
            {
                fresh.RecordAccess(now);
                await _linkRepository.UpdateAsync(fresh, autoSave: true);
            }
            await uow.CompleteAsync();
        }
        catch (AbpDbConcurrencyException)
        {
            // Bỏ qua: lượt đếm có thể thiếu 1, không ảnh hưởng người xem.
        }
    }

    private async Task<FarmerPortalResult> DenyAsync(
        FarmerAccessLink link, FarmerLinkAccessResult result, string? ipHash, string? userAgent)
    {
        await LogAsync(link.TenantId, link.Id, result, ipHash, userAgent);
        return new FarmerPortalResult { Status = result };
    }

    private async Task LogAsync(Guid? tenantId, Guid? linkId, FarmerLinkAccessResult result, string? ipHash, string? userAgent)
    {
        var log = FarmerLinkAccessLog.Create(GuidGenerator.Create(), tenantId, linkId, result, ipHash, userAgent);
        await _logRepository.InsertAsync(log, autoSave: true);
    }

    private async Task<FarmerPortalViewModel> BuildModelAsync(Farmer farmer, string? cursor, DateTime now)
    {
        // Số dư hiện tại = RunningBalance của dòng ghi sổ mới nhất (như FarmerDebtLedgerManager).
        var latestQuery = (await _ledgerRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmer.Id)
            .OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id);
        var latest = await AsyncExecuter.FirstOrDefaultAsync(latestQuery);

        // Keyset: các dòng đứng sau dòng cuối của trang trước, theo (TransactionDate, CreationTime, Id) giảm dần.
        var rowsQueryable = (await _ledgerRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmer.Id);
        if (TryParseCursor(cursor, out var cTx, out var cCreated, out var cId))
        {
            var txDate = Clock.Normalize(new DateTime(cTx));
            var created = Clock.Normalize(new DateTime(cCreated));
            rowsQueryable = rowsQueryable.Where(x =>
                x.TransactionDate < txDate
                || (x.TransactionDate == txDate && x.CreationTime < created)
                || (x.TransactionDate == txDate && x.CreationTime == created && x.Id.CompareTo(cId) < 0));
        }
        var rowsQuery = rowsQueryable
            .OrderByDescending(x => x.TransactionDate).ThenByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
            .Take(PageSize + 1);
        var rows = await AsyncExecuter.ToListAsync(rowsQuery);

        var hasMore = rows.Count > PageSize;
        var page = rows.Take(PageSize).ToList();
        var balance = VndMoney.Round(latest?.RunningBalance ?? 0m);
        return new FarmerPortalViewModel
        {
            DisplayName = FormatName(farmer.FullName),
            MaskedPhone = PiiMasker.MaskPhone(farmer.PhoneNumber),
            BalanceVnd = balance,
            BalanceDirection = FarmerPortalViewModel.DirectionOf(balance),
            AsOf = now,
            Rows = page.Select(x => new PortalLedgerRow
            {
                Date = x.TransactionDate,
                Kind = x.LedgerType,
                KindLabel = KindLabel(x.LedgerType),
                Ref = x.ReferenceNo,
                AmountVnd = VndMoney.Round(x.Amount),
                BalanceAfterVnd = VndMoney.Round(x.RunningBalance)
            }).ToList(),
            NextCursor = hasMore ? EncodeCursor(page[^1]) : null
        };
    }

    /// <summary>Cursor opaque: Base64Url của "txTicks.createdTicks.id" của dòng cuối trang.</summary>
    public static string EncodeCursor(FarmerDebtLedger last)
    {
        var raw = $"{last.TransactionDate.Ticks}.{last.CreationTime.Ticks}.{last.Id:N}";
        return Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(raw))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Cursor hỏng/không hợp lệ → false (xem như trang đầu).</summary>
    public static bool TryParseCursor(string? cursor, out long txTicks, out long createdTicks, out Guid id)
    {
        txTicks = createdTicks = 0;
        id = Guid.Empty;
        if (string.IsNullOrEmpty(cursor) || cursor.Length > 200)
            return false;
        try
        {
            var b64 = cursor.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            var parts = System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(b64)).Split('.');
            return parts.Length == 3
                && long.TryParse(parts[0], out txTicks) && txTicks > 0 && txTicks <= DateTime.MaxValue.Ticks
                && long.TryParse(parts[1], out createdTicks) && createdTicks > 0 && createdTicks <= DateTime.MaxValue.Ticks
                && Guid.TryParseExact(parts[2], "N", out id);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>"Nguyễn Văn An" → "Bác Nguyễn A."; chỉ họ + chữ cái đầu tên cuối.</summary>
    public static string FormatName(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return "Bác";
        if (parts.Length == 1)
            return "Bác " + parts[0][0] + ".";
        return "Bác " + parts[0] + " " + char.ToUpperInvariant(parts[^1][0]) + ".";
    }

    public static string KindLabel(FarmerDebtLedgerType type) => type switch
    {
        FarmerDebtLedgerType.Purchase => "Bán hàng",
        FarmerDebtLedgerType.Advance => "Ứng tiền",
        FarmerDebtLedgerType.LossAdjustment => "Trừ hao hụt",
        FarmerDebtLedgerType.Payment => "Đã trả",
        FarmerDebtLedgerType.Return => "Trả hàng",
        FarmerDebtLedgerType.Reversal => "Điều chỉnh",
        FarmerDebtLedgerType.DisputeAdjustment => "Điều chỉnh khiếu nại",
        _ => "Khác"
    };
}
