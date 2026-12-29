using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Arily.Crm;
using Arily.Enums;

namespace Arily.Inventory;

/// <summary>
/// Dựng FeatureCollection GeoJSON (RFC 7946, WGS84, thứ tự [lon, lat]) cho hồ sơ địa lý EUDR của một lô (P3-03).
/// Chỉ ghi mã vườn hoặc mã vùng trồng, KHÔNG ghi tên, SĐT, CCCD hay địa chỉ nông dân.
/// Đối chiếu văn bản gốc (EU 2023/1115, sửa bởi 2025/2650) và định dạng nộp của hệ thống thông tin EU trước khi dùng chính thức.
/// Thuộc tính cấp lô nằm ở cấp FeatureCollection (foreign member, RFC 7946 mục 6.1).
/// </summary>
public static class EudrGeoJsonBuilder
{
    public const string ProducerCountry = "VN";
    public const string NotReady = "NOT_READY";

    public static string Build(
        Lot lot,
        string? productName,
        string? hsCode,
        FarmerGarden? garden,
        IReadOnlyCollection<EudrReadinessEvaluator.Issue> issues)
    {
        using var ms = new System.IO.MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("type", "FeatureCollection");
            w.WriteString("lotCode", lot.LotCode);
            w.WriteString("productName", productName);
            w.WriteString("harvestDate", lot.HarvestDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteNumber("quantityKg", lot.ReceivedQuantityKg);
            w.WriteString("hsCode", hsCode);

            var blockers = issues.Where(i => i.Severity == EudrIssueSeverity.Blocker)
                .Select(i => i.Code).Distinct().ToList();
            if (blockers.Count > 0)
            {
                w.WriteString("readiness", NotReady);
                w.WriteStartArray("readinessIssues");
                foreach (var code in blockers) w.WriteStringValue(code);
                w.WriteEndArray();
            }

            w.WriteStartArray("features");
            if (garden != null)
                WriteFeature(w, garden);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void WriteFeature(Utf8JsonWriter w, FarmerGarden g)
    {
        w.WriteStartObject();
        w.WriteString("type", "Feature");

        w.WritePropertyName("geometry");
        if (!TryWritePolygon(w, g) && !TryWritePoint(w, g))
            w.WriteNullValue();

        w.WriteStartObject("properties");
        w.WriteString("ProductionPlace", string.IsNullOrEmpty(g.GrowingAreaCode) ? g.Id.ToString() : g.GrowingAreaCode);
        var area = EudrReadinessEvaluator.EffectiveArea(g);
        if (area.HasValue) w.WriteNumber("Area", area.Value);
        else w.WriteNull("Area");
        w.WriteString("ProducerCountry", ProducerCountry);
        w.WriteEndObject();

        w.WriteEndObject();
    }

    private static bool TryWritePoint(Utf8JsonWriter w, FarmerGarden g)
    {
        if (!EudrReadinessEvaluator.HasPoint(g)) return false;
        w.WriteStartObject();
        w.WriteString("type", "Point");
        w.WriteStartArray("coordinates");
        w.WriteRawValue(Fixed6(g.Longitude!.Value));
        w.WriteRawValue(Fixed6(g.Latitude!.Value));
        w.WriteEndArray();
        w.WriteEndObject();
        return true;
    }

    /// <summary>Đọc lại polygon đã chuẩn hoá của vườn; giữ độ chính xác sẵn có, bổ sung cho đủ tối thiểu 6 chữ số thập phân.</summary>
    private static bool TryWritePolygon(Utf8JsonWriter w, FarmerGarden g)
    {
        if (!EudrReadinessEvaluator.HasPolygon(g)) return false;

        var ring = new List<(double Lng, double Lat)>();
        try
        {
            using var doc = JsonDocument.Parse(g.BoundaryGeoJson!);
            foreach (var p in doc.RootElement.GetProperty("coordinates")[0].EnumerateArray())
                ring.Add((p[0].GetDouble(), p[1].GetDouble()));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return false;
        }
        if (ring.Count < 4) return false;

        w.WriteStartObject();
        w.WriteString("type", "Polygon");
        w.WriteStartArray("coordinates");
        w.WriteStartArray();
        foreach (var (lng, lat) in ring)
        {
            w.WriteStartArray();
            w.WriteRawValue(AtLeast6(lng));
            w.WriteRawValue(AtLeast6(lat));
            w.WriteEndArray();
        }
        w.WriteEndArray();
        w.WriteEndArray();
        w.WriteEndObject();
        return true;
    }

    private static string Fixed6(double v) => v.ToString("F6", CultureInfo.InvariantCulture);

    private static string AtLeast6(double v)
    {
        var s = v.ToString("R", CultureInfo.InvariantCulture);
        if (s.Contains('E') || s.Contains('e')) return Fixed6(v);
        var dot = s.IndexOf('.');
        var decimals = dot < 0 ? 0 : s.Length - dot - 1;
        return decimals >= EudrReadinessEvaluator.MinCoordinateDecimals ? s : Fixed6(v);
    }

    /// <summary>Tên file an toàn: eudr-{lotCode}.geojson, ký tự ngoài [A-Za-z0-9._-] đổi thành "_".</summary>
    public static string FileName(string lotCode)
    {
        var safe = new string(lotCode.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_').ToArray());
        return $"eudr-{safe}.geojson";
    }
}
