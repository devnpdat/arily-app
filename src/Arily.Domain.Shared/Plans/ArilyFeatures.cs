using System;
using System.Collections.Generic;
using System.Linq;

namespace Arily.Plans;

/// <summary>Tên feature ABP dùng cho gói cước. Giá trị lưu ở FeatureValues, provider "T" (tenant).</summary>
public static class ArilyFeatures
{
    public const string GroupName = "Arily";

    /// <summary>Tên provider FeatureValues của tenant (TenantFeatureManagementProvider).</summary>
    public const string TenantProviderName = "T";

    public const string Plan = "Arily.Plan";
    public const string MaxUsers = "Arily.MaxUsers";
    public const string MaxPurchaseTicketsPerMonth = "Arily.MaxPurchaseTicketsPerMonth";
    public const string MaxDevices = "Arily.MaxDevices";
    public const string ExcelExport = "Arily.ExcelExport";

    /// <summary>Giá trị giới hạn số nghĩa là "không giới hạn".</summary>
    public const int Unlimited = -1;
}

public static class ArilyPlanNames
{
    public const string Trial = "Trial";
    public const string Basic = "Basic";
    public const string Pro = "Pro";
}

/// <summary>Cấu hình mặc định của một gói. Khi gán gói cho tenant, các giá trị này được ghi vào FeatureValues của tenant.</summary>
public sealed record ArilyPlanPreset(
    string Name,
    int MaxUsers,
    int MaxPurchaseTicketsPerMonth,
    int MaxDevices,
    bool ExcelExport);

public static class ArilyPlans
{
    public static readonly ArilyPlanPreset Trial = new(ArilyPlanNames.Trial, 3, 100, 2, false);
    public static readonly ArilyPlanPreset Basic = new(ArilyPlanNames.Basic, 5, 1000, 3, true);
    public static readonly ArilyPlanPreset Pro = new(ArilyPlanNames.Pro, 20, ArilyFeatures.Unlimited, 10, true);

    public static IReadOnlyList<ArilyPlanPreset> All { get; } = new[] { Trial, Basic, Pro };

    /// <summary>
    /// Giá trị mặc định của feature khi tenant chưa có giá trị riêng (tenant tạo trước khi có gói cước).
    /// Dùng mức Pro để không siết tenant đang chạy.
    /// </summary>
    public static ArilyPlanPreset Default => Pro;

    public static ArilyPlanPreset? Find(string? name) =>
        All.FirstOrDefault(x => string.Equals(x.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}
