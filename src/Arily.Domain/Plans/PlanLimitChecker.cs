using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Volo.Abp.Linq;

namespace Arily.Plans;

/// <summary>Giới hạn hiện hành của một tenant. Host luôn không giới hạn.</summary>
public sealed record PlanSnapshot(
    string Plan,
    int MaxUsers,
    int MaxPurchaseTicketsPerMonth,
    int MaxDevices,
    bool ExcelExport,
    bool IsHost);

/// <summary>
/// Đọc giới hạn gói cước từ FeatureValues (provider "T") và chặn khi vượt. Host (CurrentTenant.Id == null) được miễn.
/// Gói lưu trong FeatureValues nên không cần migration.
/// </summary>
public class PlanLimitChecker : DomainService
{
    public const string HostPlanName = "Host";

    private readonly IFeatureChecker _featureChecker;
    private readonly IFeatureManager _featureManager;
    private readonly IIdentityUserRepository _userRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IAsyncQueryableExecuter _asyncExecuter;

    public PlanLimitChecker(
        IFeatureChecker featureChecker,
        IFeatureManager featureManager,
        IIdentityUserRepository userRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IAsyncQueryableExecuter asyncExecuter)
    {
        _featureChecker = featureChecker;
        _featureManager = featureManager;
        _userRepository = userRepository;
        _ticketRepository = ticketRepository;
        _asyncExecuter = asyncExecuter;
    }

    public async Task<PlanSnapshot> GetCurrentAsync()
    {
        if (CurrentTenant.Id == null)
        {
            return new PlanSnapshot(HostPlanName, ArilyFeatures.Unlimited, ArilyFeatures.Unlimited,
                ArilyFeatures.Unlimited, true, true);
        }

        var d = ArilyPlans.Default;
        return new PlanSnapshot(
            await _featureChecker.GetOrNullAsync(ArilyFeatures.Plan) ?? d.Name,
            ParseInt(await _featureChecker.GetOrNullAsync(ArilyFeatures.MaxUsers), d.MaxUsers),
            ParseInt(await _featureChecker.GetOrNullAsync(ArilyFeatures.MaxPurchaseTicketsPerMonth), d.MaxPurchaseTicketsPerMonth),
            ParseInt(await _featureChecker.GetOrNullAsync(ArilyFeatures.MaxDevices), d.MaxDevices),
            ParseBool(await _featureChecker.GetOrNullAsync(ArilyFeatures.ExcelExport), d.ExcelExport),
            false);
    }

    public Task<long> CountUsersAsync() => _userRepository.GetCountAsync();

    public async Task<int> CountTicketsThisMonthAsync()
    {
        var now = Clock.Now;
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, now.Kind);
        var query = await _ticketRepository.GetQueryableAsync();
        return await _asyncExecuter.CountAsync(query.Where(x => x.CreationTime >= start));
    }

    /// <summary>Gọi trước khi tạo người dùng mới trong tenant hiện tại.</summary>
    public async Task EnsureCanAddUserAsync()
    {
        var plan = await GetCurrentAsync();
        if (plan.IsHost || plan.MaxUsers == ArilyFeatures.Unlimited)
            return;

        if (await CountUsersAsync() >= plan.MaxUsers)
            throw new BusinessException(ArilyDomainErrorCodes.PlanMaxUsersReached).WithData("Max", plan.MaxUsers);
    }

    /// <summary>Gọi trước khi tạo phiếu cân mới trong tenant hiện tại.</summary>
    public async Task EnsureCanCreateTicketAsync()
    {
        var plan = await GetCurrentAsync();
        if (plan.IsHost || plan.MaxPurchaseTicketsPerMonth == ArilyFeatures.Unlimited)
            return;

        if (await CountTicketsThisMonthAsync() >= plan.MaxPurchaseTicketsPerMonth)
            throw new BusinessException(ArilyDomainErrorCodes.PlanMaxTicketsReached)
                .WithData("Max", plan.MaxPurchaseTicketsPerMonth);
    }

    /// <summary>Gọi trước khi xuất file (CSV/HTML để mở bằng Excel). Feature Arily.ExcelExport = false thì chặn.</summary>
    public async Task EnsureCanExportAsync()
    {
        var plan = await GetCurrentAsync();
        if (plan.IsHost || plan.ExcelExport)
            return;

        throw new BusinessException(ArilyDomainErrorCodes.PlanExportNotAllowed).WithData("Plan", plan.Plan);
    }

    /// <summary>Ghi tường minh toàn bộ giá trị của gói vào FeatureValues của tenant (không phụ thuộc giá trị mặc định).</summary>
    public async Task SetPlanAsync(Guid tenantId, ArilyPlanPreset preset)
    {
        var key = tenantId.ToString();
        await Set(ArilyFeatures.Plan, preset.Name);
        await Set(ArilyFeatures.MaxUsers, preset.MaxUsers.ToString(CultureInfo.InvariantCulture));
        await Set(ArilyFeatures.MaxPurchaseTicketsPerMonth, preset.MaxPurchaseTicketsPerMonth.ToString(CultureInfo.InvariantCulture));
        await Set(ArilyFeatures.MaxDevices, preset.MaxDevices.ToString(CultureInfo.InvariantCulture));
        await Set(ArilyFeatures.ExcelExport, preset.ExcelExport ? "true" : "false");

        Task Set(string name, string value) =>
            _featureManager.SetAsync(name, value, ArilyFeatures.TenantProviderName, key, forceToSet: true);
    }

    private static int ParseInt(string? value, int fallback) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;

    private static bool ParseBool(string? value, bool fallback) =>
        bool.TryParse(value, out var b) ? b : fallback;
}
