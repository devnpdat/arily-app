using System;
using System.Globalization;
using System.Linq;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Crm;

public class FarmerGardenBoundaryTests
{
    private const double MetersPerDegreeLat = 111194.9266; // R = 6371008.8 m

    private static FarmerGarden NewGarden() =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "Vuon 1");

    private static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static string Polygon(params (double Lng, double Lat)[] pts) =>
        "{\"type\":\"Polygon\",\"coordinates\":[[" +
        string.Join(",", pts.Select(p => $"[{Num(p.Lng)},{Num(p.Lat)}]")) + "]]}";

    /// <summary>Ô vuông sideMeters x sideMeters, góc tây-nam tại (lng0, lat0).</summary>
    private static string Square(double lng0, double lat0, double sideMeters)
    {
        var dLat = sideMeters / MetersPerDegreeLat;
        var dLng = sideMeters / (MetersPerDegreeLat * Math.Cos((lat0 + dLat / 2) * Math.PI / 180d));
        return Polygon((lng0, lat0), (lng0 + dLng, lat0), (lng0 + dLng, lat0 + dLat), (lng0, lat0 + dLat), (lng0, lat0));
    }

    private static void ShouldFail(string? geoJson, string code) =>
        Should.Throw<BusinessException>(() => NewGarden().SetBoundary(geoJson)).Code.ShouldBe(code);

    [Fact]
    public void Square_100m_Is_About_1_Hectare()
    {
        var g = NewGarden();
        g.SetBoundary(Square(105.8, 10.0, 100));

        g.BoundaryGeoJson.ShouldNotBeNull();
        ((double)g.BoundaryAreaHectare!.Value).ShouldBe(1.0, 0.02);
    }

    [Fact]
    public void Square_Near_Equator_And_At_High_Latitude_Is_Still_1_Hectare()
    {
        foreach (var lat in new[] { 0.0, 21.0, 60.0 })
        {
            var g = NewGarden();
            g.SetBoundary(Square(105.0, lat, 100));
            ((double)g.BoundaryAreaHectare!.Value).ShouldBe(1.0, 0.02);
        }
    }

    [Fact]
    public void Clockwise_And_CounterClockwise_Give_Same_Area()
    {
        var ccw = Polygon((105, 10), (105.001, 10), (105.001, 10.001), (105, 10.001), (105, 10));
        var cw = Polygon((105, 10), (105, 10.001), (105.001, 10.001), (105.001, 10), (105, 10));
        var a = NewGarden();
        var b = NewGarden();
        a.SetBoundary(ccw);
        b.SetBoundary(cw);
        a.BoundaryAreaHectare.ShouldBe(b.BoundaryAreaHectare);
        a.BoundaryAreaHectare!.Value.ShouldBeGreaterThan(0m);
    }

    [Fact]
    public void Valid_Boundary_Sets_Lat_Lng_To_Centroid_When_Missing()
    {
        var g = NewGarden();
        g.SetBoundary(Polygon((105, 10), (105.002, 10), (105.002, 10.004), (105, 10.004), (105, 10)));

        g.Longitude.ShouldNotBeNull();
        g.Latitude.ShouldNotBeNull();
        g.Longitude!.Value.ShouldBe(105.001, 1e-6);
        g.Latitude!.Value.ShouldBe(10.002, 1e-6);
    }

    [Fact]
    public void Existing_Lat_Lng_Are_Not_Overwritten()
    {
        var g = NewGarden();
        g.Latitude = 1.5;
        g.Longitude = 2.5;
        g.SetBoundary(Square(105.8, 10.0, 100));

        g.Latitude.ShouldBe(1.5);
        g.Longitude.ShouldBe(2.5);
    }

    [Fact]
    public void Only_One_Of_Lat_Lng_Present_Both_Are_Filled_From_Centroid()
    {
        var g = NewGarden();
        g.Latitude = 1.5;
        g.SetBoundary(Polygon((105, 10), (105.002, 10), (105.002, 10.004), (105, 10.004), (105, 10)));

        g.Latitude!.Value.ShouldBe(10.002, 1e-6);
        g.Longitude!.Value.ShouldBe(105.001, 1e-6);
    }

    [Fact]
    public void Null_Or_Blank_Clears_Boundary_And_Area_But_Keeps_Point()
    {
        foreach (var empty in new string?[] { null, "", "   " })
        {
            var g = NewGarden();
            g.SetBoundary(Square(105.8, 10.0, 100));
            g.BoundaryGeoJson.ShouldNotBeNull();
            var lat = g.Latitude;

            g.SetBoundary(empty);

            g.BoundaryGeoJson.ShouldBeNull();
            g.BoundaryAreaHectare.ShouldBeNull();
            g.Latitude.ShouldBe(lat);
        }
    }

    [Fact]
    public void Stored_Json_Contains_Only_Polygon_Geometry()
    {
        var g = NewGarden();
        g.SetBoundary("{\"type\":\"Polygon\",\"properties\":{\"phone\":\"0900000000\"},\"coordinates\":[[[105,10],[105.001,10],[105.001,10.001],[105,10]]]}");

        g.BoundaryGeoJson.ShouldNotBeNull();
        g.BoundaryGeoJson!.ShouldNotContain("properties");
        g.BoundaryGeoJson.ShouldNotContain("0900000000");
        g.BoundaryGeoJson.ShouldStartWith("{\"type\":\"Polygon\",\"coordinates\":[[[");
    }

    [Fact]
    public void BowTie_Self_Intersecting_Throws()
    {
        ShouldFail(Polygon((105, 10), (105.001, 10.001), (105.001, 10), (105, 10.001), (105, 10)),
            ArilyDomainErrorCodes.GardenBoundarySelfIntersecting);
    }

    [Fact]
    public void Edges_Touching_At_A_Vertex_Is_Rejected()
    {
        // đỉnh thứ 5 nằm trên cạnh đầu tiên
        ShouldFail(Polygon((105, 10), (105.002, 10), (105.002, 10.002), (105.001, 10), (105.001, 10.002), (105, 10.002), (105, 10)),
            ArilyDomainErrorCodes.GardenBoundarySelfIntersecting);
    }

    [Fact]
    public void Square_And_Concave_L_Shape_Are_Not_Self_Intersecting()
    {
        var sq = NewGarden();
        sq.SetBoundary(Square(105.8, 10.0, 100));
        sq.BoundaryGeoJson.ShouldNotBeNull();

        var l = NewGarden();
        l.SetBoundary(Polygon((105, 10), (105.002, 10), (105.002, 10.001), (105.001, 10.001), (105.001, 10.002), (105, 10.002), (105, 10)));
        l.BoundaryAreaHectare!.Value.ShouldBeGreaterThan(0m);
    }

    [Fact]
    public void Not_Closed_Throws()
    {
        ShouldFail(Polygon((105, 10), (105.001, 10), (105.001, 10.001), (105, 10.001)),
            ArilyDomainErrorCodes.GardenBoundaryNotClosed);
    }

    [Fact]
    public void Fewer_Than_4_Points_Throws()
    {
        ShouldFail(Polygon((105, 10), (105.001, 10), (105, 10)),
            ArilyDomainErrorCodes.GardenBoundaryPointCountInvalid);
    }

    [Fact]
    public void More_Than_500_Points_Throws()
    {
        var pts = Enumerable.Range(0, 500)
            .Select(i => (105 + i * 1e-6, 10 + (i % 2) * 1e-6))
            .Append((105.0, 10.0))
            .ToArray(); // 501 điểm
        ShouldFail(Polygon(pts), ArilyDomainErrorCodes.GardenBoundaryPointCountInvalid);
    }

    [Fact]
    public void Exactly_500_Points_Is_Accepted()
    {
        // 499 điểm trên cung nhỏ + điểm đóng = 500
        var pts = Enumerable.Range(0, 499)
            .Select(i => (105 + 0.0005 * Math.Sin(i * 2 * Math.PI / 499), 10 + 0.0005 * Math.Cos(i * 2 * Math.PI / 499)))
            .ToList();
        pts.Add(pts[0]);
        pts.Count.ShouldBe(500);

        var g = NewGarden();
        g.SetBoundary(Polygon(pts.ToArray()));
        g.BoundaryAreaHectare!.Value.ShouldBeGreaterThan(0m);
    }

    [Theory]
    [InlineData(181, 10)]
    [InlineData(-180.5, 10)]
    [InlineData(105, 90.5)]
    [InlineData(105, -91)]
    public void Coordinate_Out_Of_Range_Throws(double lng, double lat)
    {
        ShouldFail(Polygon((lng, lat), (105.001, 10), (105.001, 10.001), (lng, lat)),
            ArilyDomainErrorCodes.GardenBoundaryCoordinateOutOfRange);
    }

    [Theory]
    [InlineData("{\"type\":\"Point\",\"coordinates\":[105,10]}")]
    [InlineData("{\"type\":\"MultiPolygon\",\"coordinates\":[]}")]
    [InlineData("{\"type\":\"polygon\",\"coordinates\":[[[105,10],[105.001,10],[105.001,10.001],[105,10]]]}")]
    [InlineData("{\"coordinates\":[[[105,10],[105.001,10],[105.001,10.001],[105,10]]]}")]
    [InlineData("[1,2,3]")]
    public void Not_A_Polygon_Throws(string json)
    {
        ShouldFail(json, ArilyDomainErrorCodes.GardenBoundaryNotPolygon);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("{\"type\":\"Polygon\"")]
    [InlineData("abc")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":\"x\"}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[105,10],[105.001,10],[105.001,10.001],[\"a\",\"b\"]]]}")]
    [InlineData("{\"type\":\"Polygon\",\"coordinates\":[[[105],[105.001,10],[105.001,10.001],[105]]]}")]
    public void Broken_Json_Throws(string json)
    {
        ShouldFail(json, ArilyDomainErrorCodes.GardenBoundaryInvalidJson);
    }

    [Fact]
    public void Polygon_With_Hole_Is_Rejected()
    {
        const string json = "{\"type\":\"Polygon\",\"coordinates\":[" +
            "[[105,10],[105.01,10],[105.01,10.01],[105,10.01],[105,10]]," +
            "[[105.002,10.002],[105.004,10.002],[105.004,10.004],[105.002,10.002]]]}";
        ShouldFail(json, ArilyDomainErrorCodes.GardenBoundaryHolesNotSupported);
    }

    [Fact]
    public void Degenerate_Zero_Area_Throws()
    {
        ShouldFail(Polygon((105, 10), (105.001, 10), (105.002, 10), (105, 10)),
            ArilyDomainErrorCodes.GardenBoundaryAreaOutOfRange);
    }

    [Fact]
    public void Area_Over_1000_Hectare_Throws()
    {
        // ~ 4 km x 4 km = 1600 ha
        ShouldFail(Square(105.0, 10.0, 4000), ArilyDomainErrorCodes.GardenBoundaryAreaOutOfRange);
    }

    [Fact]
    public void Area_Just_Under_1000_Hectare_Is_Accepted()
    {
        var g = NewGarden();
        g.SetBoundary(Square(105.0, 10.0, 3000)); // ~900 ha
        ((double)g.BoundaryAreaHectare!.Value).ShouldBe(900.0, 18.0);
    }

    [Fact]
    public void Over_64KB_Throws()
    {
        var json = Square(105.8, 10.0, 100) + new string(' ', 70 * 1024);
        ShouldFail(json, ArilyDomainErrorCodes.GardenBoundaryTooLarge);
    }

    [Fact]
    public void Failed_SetBoundary_Does_Not_Change_Existing_State()
    {
        var g = NewGarden();
        g.SetBoundary(Square(105.8, 10.0, 100));
        var json = g.BoundaryGeoJson;
        var area = g.BoundaryAreaHectare;

        Should.Throw<BusinessException>(() => g.SetBoundary("{bad"));

        g.BoundaryGeoJson.ShouldBe(json);
        g.BoundaryAreaHectare.ShouldBe(area);
    }
}
