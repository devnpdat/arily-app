using System;
using System.Collections.Generic;
using System.Linq;
using Arily.Crm;
using Arily.Enums;

namespace Arily.Inventory;

/// <summary>
/// Kiểm tra độ đủ dữ liệu hồ sơ địa lý EUDR của một lô (P3-03), thuần tính toán, không truy cập DB.
/// Căn cứ: Quy định (EU) 2023/1115, sửa bởi 2025/2650, áp dụng từ 30/12/2026 cho DN lớn/vừa.
/// Đối chiếu văn bản gốc trước khi dùng chính thức.
/// Quy tắc đang áp dụng:
/// - Mỗi lô cần vị trí của mọi mảnh vườn sản xuất ra nó (lô hiện chỉ gắn 1 vườn qua Lot.GardenId).
/// - Vườn &gt; 4 ha bắt buộc polygon; vườn &lt;= 4 ha chỉ cần 1 điểm, có polygon thì dùng polygon.
/// - Toạ độ WGS84, tối thiểu 6 chữ số thập phân.
/// - Cần ngày thu hoạch và khối lượng (kg).
/// - Mốc không phá rừng là 31/12/2020. Hệ thống KHÔNG tự kết luận, chỉ nhắc khi vườn chưa có tự khai.
/// Nếu sửa ngưỡng ở đây, cập nhật cả điều kiện DB trong LotAppService.BuildEudrNotReadyQueryAsync.
/// </summary>
public static class EudrReadinessEvaluator
{
    public const decimal PolygonRequiredAboveHectare = 4m;
    public const int MinCoordinateDecimals = 6;

    public readonly record struct Issue(string Code, EudrIssueSeverity Severity, Guid? GardenId);

    /// <param name="garden">Vườn nguồn của lô; null khi lô không có vườn hoặc vườn không còn (xoá mềm).</param>
    /// <param name="productHsCode">Mã HS của sản phẩm trong lô; thiếu thì chỉ cảnh báo (không chặn).</param>
    public static List<Issue> Evaluate(Lot lot, FarmerGarden? garden, string? productHsCode = null)
    {
        var issues = new List<Issue>();

        if (garden == null)
            issues.Add(new Issue(EudrIssueCodes.NoGarden, EudrIssueSeverity.Blocker, null));
        else
            EvaluateGarden(garden, issues);

        if (!lot.HarvestDate.HasValue)
            issues.Add(new Issue(EudrIssueCodes.MissingHarvestDate, EudrIssueSeverity.Blocker, null));
        if (lot.ReceivedQuantityKg <= 0)
            issues.Add(new Issue(EudrIssueCodes.MissingQuantity, EudrIssueSeverity.Blocker, null));
        if (string.IsNullOrWhiteSpace(productHsCode))
            issues.Add(new Issue(EudrIssueCodes.MissingHsCode, EudrIssueSeverity.Warning, null));

        return issues;
    }

    public static bool HasBlocker(Lot lot, FarmerGarden? garden) =>
        Evaluate(lot, garden).Any(i => i.Severity == EudrIssueSeverity.Blocker);

    public static bool HasPolygon(FarmerGarden g) => !string.IsNullOrWhiteSpace(g.BoundaryGeoJson);

    public static bool HasPoint(FarmerGarden g) => g.Latitude.HasValue && g.Longitude.HasValue;

    /// <summary>Diện tích dùng để xét ngưỡng: ranh giới đo được ưu tiên, không có thì diện tích khai.</summary>
    public static decimal? EffectiveArea(FarmerGarden g) => g.BoundaryAreaHectare ?? g.AreaHectare;

    private static void EvaluateGarden(FarmerGarden g, List<Issue> issues)
    {
        var hasPolygon = HasPolygon(g);
        var hasPoint = HasPoint(g);

        if (!hasPolygon && !hasPoint)
            issues.Add(new Issue(EudrIssueCodes.GardenNoLocation, EudrIssueSeverity.Blocker, g.Id));

        var area = EffectiveArea(g);
        if (area == null)
            issues.Add(new Issue(EudrIssueCodes.UnknownArea, EudrIssueSeverity.Warning, g.Id));
        else if (area > PolygonRequiredAboveHectare && !hasPolygon)
            issues.Add(new Issue(EudrIssueCodes.GardenPolygonRequired, EudrIssueSeverity.Blocker, g.Id));

        if (!hasPolygon && hasPoint
            && (CountDecimals(g.Latitude!.Value) < MinCoordinateDecimals
                || CountDecimals(g.Longitude!.Value) < MinCoordinateDecimals))
            issues.Add(new Issue(EudrIssueCodes.PointLowPrecision, EudrIssueSeverity.Warning, g.Id));

        if (g.DeforestationFreeDeclaredAt == null)
            issues.Add(new Issue(EudrIssueCodes.NoDeforestationDeclaration, EudrIssueSeverity.Warning, g.Id));
    }

    /// <summary>Số chữ số thập phân của toạ độ (double làm tròn 15 chữ số có nghĩa khi đổi sang decimal).</summary>
    public static int CountDecimals(double value)
    {
        if (!double.IsFinite(value)) return 0;
        var bits = decimal.GetBits((decimal)value);
        return (bits[3] >> 16) & 0xFF;
    }
}
