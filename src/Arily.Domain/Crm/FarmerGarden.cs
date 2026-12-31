using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Crm;

public class FarmerGarden : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid ProductCategoryId { get; set; }
    public string GardenName { get; set; } = null!;

    /// <summary>Diện tích (hectare)</summary>
    public decimal? AreaHectare { get; set; }

    /// <summary>Sản lượng ước tính (kg)</summary>
    public decimal? EstimatedYieldKg { get; set; }

    // [DisableAuditing] trên các cột PII mã hoá: entity history ghi bản rõ (trước ValueConverter), xem W-18 #4c.
    [DisableAuditing]
    public double? Latitude { get; set; }
    [DisableAuditing]
    public double? Longitude { get; set; }
    public string? Address { get; set; }
    public string? Note { get; set; }
    public CommonStatus Status { get; set; }

    /// <summary>Ranh giới vườn: GeoJSON Polygon (chỉ geometry), tối đa 64 KB. Chỉ đặt qua <see cref="SetBoundary"/>.</summary>
    [DisableAuditing]
    public string? BoundaryGeoJson { get; private set; }

    /// <summary>Diện tích ranh giới (ha), server tính từ polygon.</summary>
    public decimal? BoundaryAreaHectare { get; private set; }

    /// <summary>Mã vùng trồng (PUC), đã chuẩn hoá; nhiều hộ có thể chung một mã. Chỉ đặt qua <see cref="SetGrowingAreaCode"/>.</summary>
    public string? GrowingAreaCode { get; private set; }

    /// <summary>Đặt mã vùng trồng: Trim + ToUpperInvariant, chỉ [A-Z0-9-./_], tối đa 50. null/rỗng = xoá.</summary>
    public void SetGrowingAreaCode(string? code)
    {
        GrowingAreaCode = ExportCodeNormalizer.NormalizeGrowingAreaCode(code);
    }

    /// <summary>
    /// Thời điểm vườn tự khai "không chuyển đổi rừng sau 31/12/2020" (UTC). null = chưa khai.
    /// Đây chỉ là tự khai được lưu lại, hệ thống KHÔNG tự kết luận lô không phá rừng. Chỉ đặt qua <see cref="SetDeforestationDeclaration"/>.
    /// </summary>
    public DateTime? DeforestationFreeDeclaredAt { get; private set; }

    public DeforestationDeclarationSource? DeforestationFreeDeclarationSource { get; private set; }

    /// <summary>Mã tham chiếu bằng chứng (số phiếu, tên file...). Bắt buộc khi khai bằng giấy hoặc bằng lời.</summary>
    public string? DeforestationFreeEvidenceRef { get; private set; }

    public const int MaxEvidenceRefLength = 200;

    /// <summary>
    /// Ghi tự khai không chuyển đổi rừng. Giấy/miệng bắt buộc có EvidenceRef (cùng ý với consent).
    /// Kiểm tra hết rồi mới gán nên lỗi không để vườn nửa vời. Không được ở tương lai (dung sai 5 phút).
    /// </summary>
    public void SetDeforestationDeclaration(
        DeforestationDeclarationSource source, string? evidenceRef, DateTime? declaredAt, DateTime now)
    {
        if (!Enum.IsDefined(source))
            throw new BusinessException(ArilyDomainErrorCodes.DeforestationSourceInvalid);

        var evidence = string.IsNullOrWhiteSpace(evidenceRef) ? null : evidenceRef.Trim();
        if (evidence != null && evidence.Length > MaxEvidenceRefLength)
            throw new BusinessException(ArilyDomainErrorCodes.DeforestationEvidenceTooLong);
        if (evidence == null && source != DeforestationDeclarationSource.App)
            throw new BusinessException(ArilyDomainErrorCodes.DeforestationEvidenceRequired);

        var at = declaredAt ?? now;
        if (at > now.AddMinutes(5))
            throw new BusinessException(ArilyDomainErrorCodes.DeforestationDeclaredAtInvalid);

        DeforestationFreeDeclaredAt = at;
        DeforestationFreeDeclarationSource = source;
        DeforestationFreeEvidenceRef = evidence;
    }

    public void ClearDeforestationDeclaration()
    {
        DeforestationFreeDeclaredAt = null;
        DeforestationFreeDeclarationSource = null;
        DeforestationFreeEvidenceRef = null;
    }

    public const int MaxBoundaryBytes = 64 * 1024;
    public const int MinBoundaryPoints = 4;
    public const int MaxBoundaryPoints = 500;
    public const double MaxBoundaryAreaHectare = 1000d;

    protected FarmerGarden() { }

    /// <summary>
    /// Đặt/xoá ranh giới. null hoặc rỗng: xoá ranh giới và diện tích.
    /// Nếu có giá trị: validate, lưu dạng chuẩn hoá (chỉ type + coordinates, bỏ độ cao),
    /// tính diện tích, và gán tâm vào Latitude/Longitude khi chưa có đủ cả hai.
    /// Polygon có vòng lỗ (nhiều hơn 1 vòng) bị từ chối.
    /// </summary>
    public void SetBoundary(string? geoJson)
    {
        if (string.IsNullOrWhiteSpace(geoJson))
        {
            BoundaryGeoJson = null;
            BoundaryAreaHectare = null;
            return;
        }

        if (Encoding.UTF8.GetByteCount(geoJson) > MaxBoundaryBytes)
            throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryTooLarge);

        var ring = ParseOuterRing(geoJson);
        if (HasSelfIntersection(ring))
            throw new BusinessException(ArilyDomainErrorCodes.GardenBoundarySelfIntersecting);
        var areaHa = ComputeAreaHectare(ring);
        if (!(areaHa > 0d) || areaHa > MaxBoundaryAreaHectare)
            throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryAreaOutOfRange);

        var canonical = Serialize(ring);
        if (Encoding.UTF8.GetByteCount(canonical) > MaxBoundaryBytes)
            throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryTooLarge);

        BoundaryGeoJson = canonical;
        BoundaryAreaHectare = Math.Round((decimal)areaHa, 4, MidpointRounding.AwayFromZero);

        if (Latitude == null || Longitude == null)
        {
            var n = ring.Length - 1; // bỏ điểm đóng
            double sumLng = 0, sumLat = 0;
            for (var i = 0; i < n; i++)
            {
                sumLng += ring[i].Lng;
                sumLat += ring[i].Lat;
            }
            Longitude = Math.Round(sumLng / n, 7);
            Latitude = Math.Round(sumLat / n, 7);
        }
    }

    private static (double Lng, double Lat)[] ParseOuterRing(string geoJson)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(geoJson, new JsonDocumentOptions { MaxDepth = 8 });
        }
        catch (JsonException)
        {
            throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryInvalidJson);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String
                || type.GetString() != "Polygon")
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryNotPolygon);

            if (!root.TryGetProperty("coordinates", out var rings)
                || rings.ValueKind != JsonValueKind.Array)
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryInvalidJson);

            var ringCount = rings.GetArrayLength();
            if (ringCount == 0)
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryInvalidJson);
            if (ringCount > 1)
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryHolesNotSupported);

            var outer = rings[0];
            if (outer.ValueKind != JsonValueKind.Array)
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryInvalidJson);

            var count = outer.GetArrayLength();
            if (count < MinBoundaryPoints || count > MaxBoundaryPoints)
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryPointCountInvalid);

            var points = new (double Lng, double Lat)[count];
            var idx = 0;
            foreach (var p in outer.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() < 2)
                    throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryInvalidJson);
                var lngEl = p[0];
                var latEl = p[1];
                if (lngEl.ValueKind != JsonValueKind.Number || latEl.ValueKind != JsonValueKind.Number
                    || !lngEl.TryGetDouble(out var lng) || !latEl.TryGetDouble(out var lat)
                    || double.IsNaN(lng) || double.IsInfinity(lng) || double.IsNaN(lat) || double.IsInfinity(lat))
                    throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryInvalidJson);
                if (lng < -180d || lng > 180d || lat < -90d || lat > 90d)
                    throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryCoordinateOutOfRange);
                points[idx++] = (lng, lat);
            }

            if (points[0] != points[count - 1])
                throw new BusinessException(ArilyDomainErrorCodes.GardenBoundaryNotClosed);

            return points;
        }
    }

    /// <summary>
    /// Kiểm tra các cạnh không kề nhau có cắt hoặc chạm nhau không (O(n²), n ≤ 500).
    /// Làm phẳng theo (lng, lat); kinh độ được "mở" liên tục để vòng qua kinh tuyến 180° không bị sai.
    /// </summary>
    private static bool HasSelfIntersection((double Lng, double Lat)[] ring)
    {
        var n = ring.Length;
        var x = new double[n];
        var y = new double[n];
        x[0] = ring[0].Lng;
        y[0] = ring[0].Lat;
        for (var i = 1; i < n; i++)
        {
            var d = ring[i].Lng - ring[i - 1].Lng;
            if (d > 180d) d -= 360d;
            else if (d < -180d) d += 360d;
            x[i] = x[i - 1] + d;
            y[i] = ring[i].Lat;
        }

        var edges = n - 1;
        for (var i = 0; i < edges; i++)
        {
            for (var j = i + 2; j < edges; j++)
            {
                if (i == 0 && j == edges - 1) continue; // cạnh đầu và cạnh cuối kề nhau qua điểm đóng
                if (SegmentsIntersect(x[i], y[i], x[i + 1], y[i + 1], x[j], y[j], x[j + 1], y[j + 1]))
                    return true;
            }
        }
        return false;
    }

    private static bool SegmentsIntersect(
        double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
    {
        var d1 = Orient(cx, cy, dx, dy, ax, ay);
        var d2 = Orient(cx, cy, dx, dy, bx, by);
        var d3 = Orient(ax, ay, bx, by, cx, cy);
        var d4 = Orient(ax, ay, bx, by, dx, dy);

        if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
            return true;

        // chạm hoặc chồng nhau (thẳng hàng)
        return (d1 == 0 && OnSegment(cx, cy, dx, dy, ax, ay))
               || (d2 == 0 && OnSegment(cx, cy, dx, dy, bx, by))
               || (d3 == 0 && OnSegment(ax, ay, bx, by, cx, cy))
               || (d4 == 0 && OnSegment(ax, ay, bx, by, dx, dy));
    }

    private static double Orient(double ax, double ay, double bx, double by, double px, double py) =>
        (bx - ax) * (py - ay) - (by - ay) * (px - ax);

    private static bool OnSegment(double ax, double ay, double bx, double by, double px, double py) =>
        px >= Math.Min(ax, bx) && px <= Math.Max(ax, bx) && py >= Math.Min(ay, by) && py <= Math.Max(ay, by);

    /// <summary>Diện tích cầu (Chamberlain–Duquette), bán kính trung bình 6371008.8 m, trả về ha.</summary>
    private static double ComputeAreaHectare((double Lng, double Lat)[] ring)
    {
        const double radius = 6371008.8d;
        const double toRad = Math.PI / 180d;
        double sum = 0;
        for (var i = 0; i < ring.Length - 1; i++)
        {
            var (lng1, lat1) = ring[i];
            var (lng2, lat2) = ring[i + 1];
            var dLng = (lng2 - lng1) * toRad;
            // chuẩn hoá về (-π, π] để vòng cắt kinh tuyến 180° không bị sai
            if (dLng > Math.PI) dLng -= 2 * Math.PI;
            else if (dLng < -Math.PI) dLng += 2 * Math.PI;
            sum += dLng * (2 + Math.Sin(lat1 * toRad) + Math.Sin(lat2 * toRad));
        }

        var areaM2 = Math.Abs(sum * radius * radius / 2d);
        return areaM2 / 10000d;
    }

    private static string Serialize((double Lng, double Lat)[] ring)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("type", "Polygon");
            w.WritePropertyName("coordinates");
            w.WriteStartArray();
            w.WriteStartArray();
            foreach (var (lng, lat) in ring)
            {
                w.WriteStartArray();
                w.WriteNumberValue(lng);
                w.WriteNumberValue(lat);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public FarmerGarden(Guid id, Guid? tenantId, Guid farmerId, Guid productCategoryId, string gardenName) : base(id)
    {
        TenantId = tenantId;
        FarmerId = farmerId;
        ProductCategoryId = productCategoryId;
        GardenName = gardenName;
        Status = CommonStatus.Active;
    }

    /// <summary>P2-08: bỏ toạ độ, ranh giới, địa chỉ và văn bản tự do; giữ diện tích và sản lượng ước tính.</summary>
    public void Anonymize(string anonymousName)
    {
        GardenName = anonymousName;
        Latitude = null;
        Longitude = null;
        Address = null;
        Note = null;
        SetBoundary(null);
        ClearDeforestationDeclaration();
    }
}
