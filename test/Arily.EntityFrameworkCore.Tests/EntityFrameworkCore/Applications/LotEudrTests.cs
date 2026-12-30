using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Arily.Enums;
using Arily.Inventory;
using Arily.Inventory.Lots;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P3-03: hồ sơ địa lý EUDR theo lô (readiness, GeoJSON, danh sách lô EU chưa sẵn sàng).</summary>
public class LotEudrTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0907654321";
    private const string FarmerName = "Tran Thi Hoa";
    private const string Boundary =
        "{\"type\":\"Polygon\",\"coordinates\":[[[108.0,12.0],[108.001,12.0],[108.001,12.001],[108.0,12.001],[108.0,12.0]]]}";

    private readonly ILotAppService _lots;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly ICurrentTenant _currentTenant;

    public LotEudrTests()
    {
        _lots = GetRequiredService<ILotAppService>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _gardenRepository = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _lotRepository = GetRequiredService<IRepository<Lot, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private record Seed(Guid LotId, Guid GardenId);

    /// <summary>Mặc định: vườn 2 ha, điểm 6 chữ số, đã tự khai, lô EU có ngày thu hoạch và 100 kg.</summary>
    private async Task<Seed> SeedAsync(
        string suffix,
        decimal? area = 2m,
        double? lat = 12.123456,
        double? lon = 108.654321,
        string? boundary = null,
        bool declared = true,
        bool withGarden = true,
        bool harvest = true,
        decimal quantity = 100m,
        string? market = "EU",
        string? growingArea = null,
        string? hsCode = "0901.11")
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-" + suffix, FarmerName, Phone);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var garden = new FarmerGarden(Guid.NewGuid(), _currentTenant.Id, farmer.Id, Guid.NewGuid(), "Vuon " + suffix)
        {
            AreaHectare = area,
            Latitude = lat,
            Longitude = lon
        };
        if (boundary != null) garden.SetBoundary(boundary);
        if (growingArea != null) garden.SetGrowingAreaCode(growingArea);
        if (declared)
            garden.SetDeforestationDeclaration(DeforestationDeclarationSource.Paper, "Phieu so 01", null, DateTime.UtcNow);
        if (withGarden)
            await WithUnitOfWorkAsync(() => _gardenRepository.InsertAsync(garden));

        var product = new Product(Guid.NewGuid(), _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(), "SP-" + suffix, "Ca phe nhan");
        product.SetHsCode(hsCode);
        await WithUnitOfWorkAsync(() => _productRepository.InsertAsync(product));

        var lot = new Lot(Guid.NewGuid(), _currentTenant.Id, "LOT-" + suffix, Guid.NewGuid(), farmer.Id, product.Id,
            Guid.NewGuid(), 100m, new DateTime(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc));
        lot.ReceivedQuantityKg = quantity;
        lot.SetSource(Guid.NewGuid(), withGarden ? garden.Id : null);
        lot.SetOrigin(null, null, harvest ? new DateOnly(2026, 11, 20) : null, market);
        await WithUnitOfWorkAsync(() => _lotRepository.InsertAsync(lot));
        return new Seed(lot.Id, garden.Id);
    }

    private async Task<EudrReadinessDto> ReadinessAsync(Guid lotId) =>
        await WithUnitOfWorkAsync(() => _lots.GetEudrReadinessAsync(lotId));

    private static string[] Codes(EudrReadinessDto dto, EudrIssueSeverity severity) =>
        dto.Issues.Where(i => i.Severity == severity).Select(i => i.Code).ToArray();

    [Fact]
    public async Task Ready_Lot_Has_No_Issues()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("R1");
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeTrue();
            dto.Issues.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Missing_HsCode_Is_Warning_Not_Blocker()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("H1", hsCode: null);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeTrue();
            Codes(dto, EudrIssueSeverity.Blocker).ShouldBeEmpty();
            Codes(dto, EudrIssueSeverity.Warning).ShouldContain(EudrIssueCodes.MissingHsCode);
        }
    }

    [Fact]
    public async Task GeoJson_HsCode_Is_Null_And_Warned_When_Product_Has_None()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("H2", hsCode: null);
            var content = await WithUnitOfWorkAsync(() => _lots.GetEudrGeoJsonAsync(s.LotId));
            using var ms = new MemoryStream();
            await content.GetStream().CopyToAsync(ms);
            using var doc = JsonDocument.Parse(ms.ToArray());
            doc.RootElement.GetProperty("hsCode").ValueKind.ShouldBe(JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task No_Garden_Is_Blocker()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("B1", withGarden: false);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeFalse();
            Codes(dto, EudrIssueSeverity.Blocker).ShouldContain(EudrIssueCodes.NoGarden);
        }
    }

    [Fact]
    public async Task Garden_Without_Location_Is_Blocker()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("B2", lat: null, lon: null);
            var dto = await ReadinessAsync(s.LotId);
            Codes(dto, EudrIssueSeverity.Blocker).ShouldContain(EudrIssueCodes.GardenNoLocation);
        }
    }

    [Fact]
    public async Task Garden_Exactly_4ha_Without_Polygon_Is_Ready()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("B3", area: 4m);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeTrue();
            Codes(dto, EudrIssueSeverity.Blocker).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Garden_Over_4ha_Without_Polygon_Needs_Polygon()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("B4", area: 4.01m);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeFalse();
            Codes(dto, EudrIssueSeverity.Blocker).ShouldContain(EudrIssueCodes.GardenPolygonRequired);
        }
    }

    [Fact]
    public async Task Garden_Over_4ha_With_Polygon_Is_Ready()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("B5", area: 6m, boundary: Boundary);
            var dto = await ReadinessAsync(s.LotId);
            Codes(dto, EudrIssueSeverity.Blocker).ShouldNotContain(EudrIssueCodes.GardenPolygonRequired);
        }
    }

    [Fact]
    public async Task Missing_HarvestDate_And_Quantity_Are_Blockers()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("B6", harvest: false, quantity: 0m);
            var dto = await ReadinessAsync(s.LotId);
            var blockers = Codes(dto, EudrIssueSeverity.Blocker);
            blockers.ShouldContain(EudrIssueCodes.MissingHarvestDate);
            blockers.ShouldContain(EudrIssueCodes.MissingQuantity);
        }
    }

    [Fact]
    public async Task Point_Under_6_Decimals_Is_Warning_Only()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("W1", lat: 12.12345, lon: 108.654321);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeTrue();
            Codes(dto, EudrIssueSeverity.Warning).ShouldContain(EudrIssueCodes.PointLowPrecision);
        }
    }

    [Fact]
    public async Task No_Declaration_Is_Warning()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("W2", declared: false);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeTrue();
            Codes(dto, EudrIssueSeverity.Warning).ShouldContain(EudrIssueCodes.NoDeforestationDeclaration);
        }
    }

    [Fact]
    public async Task Unknown_Area_Is_Warning()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("W3", area: null);
            var dto = await ReadinessAsync(s.LotId);
            dto.IsReady.ShouldBeTrue();
            Codes(dto, EudrIssueSeverity.Warning).ShouldContain(EudrIssueCodes.UnknownArea);
        }
    }

    [Fact]
    public async Task Paper_Declaration_Without_Evidence_Throws()
    {
        var garden = new FarmerGarden(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "V");
        var ex = Should.Throw<BusinessException>(() =>
            garden.SetDeforestationDeclaration(DeforestationDeclarationSource.Paper, null, null, DateTime.UtcNow));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.DeforestationEvidenceRequired);
        Should.Throw<BusinessException>(() =>
            garden.SetDeforestationDeclaration(DeforestationDeclarationSource.Verbal, "  ", null, DateTime.UtcNow));
        garden.DeforestationFreeDeclaredAt.ShouldBeNull();

        garden.SetDeforestationDeclaration(DeforestationDeclarationSource.App, null, null, DateTime.UtcNow);
        garden.DeforestationFreeDeclaredAt.ShouldNotBeNull();
        garden.ClearDeforestationDeclaration();
        garden.DeforestationFreeDeclaredAt.ShouldBeNull();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task EudrNotReady_Flag_Only_For_Eu_Lot_With_Blocker()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var bad = await SeedAsync("F1", lat: null, lon: null);
            var good = await SeedAsync("F2");
            var badOtherMarket = await SeedAsync("F3", lat: null, lon: null, market: "JP");

            (await WithUnitOfWorkAsync(() => _lots.GetAsync(bad.LotId))).ComplianceWarnings
                .ShouldContain(LotComplianceWarnings.EudrNotReady);
            (await WithUnitOfWorkAsync(() => _lots.GetAsync(good.LotId))).ComplianceWarnings
                .ShouldNotContain(LotComplianceWarnings.EudrNotReady);
            (await WithUnitOfWorkAsync(() => _lots.GetAsync(badOtherMarket.LotId))).ComplianceWarnings
                .ShouldNotContain(LotComplianceWarnings.EudrNotReady);
        }
    }

    [Fact]
    public async Task NotReady_List_Returns_Only_Eu_Lots_With_Blocker_And_Caps_Page()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var noLoc = await SeedAsync("L1", lat: null, lon: null);
            var big = await SeedAsync("L2", area: 5m);
            var noGarden = await SeedAsync("L3", withGarden: false);
            var noHarvest = await SeedAsync("L4", harvest: false);
            var good = await SeedAsync("L5");
            var exactly4 = await SeedAsync("L6", area: 4m);
            var otherMarket = await SeedAsync("L7", lat: null, lon: null, market: "US");

            var result = await WithUnitOfWorkAsync(() =>
                _lots.GetEudrNotReadyListAsync(new GetEudrNotReadyLotsInput { MaxResultCount = 1000 }));

            var ids = result.Items.Select(x => x.Id).ToList();
            ids.ShouldBe(ids.Distinct().ToList());
            ids.ShouldContain(noLoc.LotId);
            ids.ShouldContain(big.LotId);
            ids.ShouldContain(noGarden.LotId);
            ids.ShouldContain(noHarvest.LotId);
            ids.ShouldNotContain(good.LotId);
            ids.ShouldNotContain(exactly4.LotId);
            ids.ShouldNotContain(otherMarket.LotId);
            result.TotalCount.ShouldBe(4);
            result.Items.ShouldAllBe(x => x.ComplianceWarnings.Contains(LotComplianceWarnings.EudrNotReady));

            var page = await WithUnitOfWorkAsync(() =>
                _lots.GetEudrNotReadyListAsync(new GetEudrNotReadyLotsInput { MaxResultCount = 2, SkipCount = 1 }));
            page.Items.Count.ShouldBe(2);
            page.TotalCount.ShouldBe(4);
        }
    }

    [Fact]
    public async Task GeoJson_Point_Is_LonLat_With_6_Digits_And_No_Pii()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("G1", lat: 12.5, lon: 108.1234567, growingArea: "VN-DL-001");
            var content = await WithUnitOfWorkAsync(() => _lots.GetEudrGeoJsonAsync(s.LotId));
            content.ContentType.ShouldBe("application/geo+json");
            content.FileName.ShouldBe("eudr-LOT-G1.geojson");

            using var ms = new MemoryStream();
            await content.GetStream().CopyToAsync(ms);
            var json = Encoding.UTF8.GetString(ms.ToArray());

            json.ShouldNotContain("FullName");
            json.ShouldNotContain("PhoneNumber");
            json.ShouldNotContain(FarmerName);
            json.ShouldNotContain(Phone);

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            root.GetProperty("type").GetString().ShouldBe("FeatureCollection");
            root.GetProperty("lotCode").GetString().ShouldBe("LOT-G1");
            root.GetProperty("productName").GetString().ShouldBe("Ca phe nhan");
            root.GetProperty("harvestDate").GetString().ShouldBe("2026-11-20");
            root.GetProperty("quantityKg").GetDecimal().ShouldBe(100m);
            root.GetProperty("hsCode").GetString().ShouldBe("0901.11");
            root.TryGetProperty("readiness", out _).ShouldBeFalse();

            var feature = root.GetProperty("features")[0];
            var geometry = feature.GetProperty("geometry");
            geometry.GetProperty("type").GetString().ShouldBe("Point");
            var coords = geometry.GetProperty("coordinates");
            coords[0].GetDouble().ShouldBe(108.123457); // lon trước
            coords[1].GetDouble().ShouldBe(12.5);       // lat sau
            json.ShouldContain("[108.123457,12.500000]");

            var props = feature.GetProperty("properties");
            props.GetProperty("ProductionPlace").GetString().ShouldBe("VN-DL-001");
            props.GetProperty("Area").GetDecimal().ShouldBe(2m);
            props.GetProperty("ProducerCountry").GetString().ShouldBe("VN");
        }
    }

    [Fact]
    public async Task GeoJson_Uses_Polygon_When_Present_And_Garden_Id_When_No_Growing_Area()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("G2", area: null, boundary: Boundary);
            var content = await WithUnitOfWorkAsync(() => _lots.GetEudrGeoJsonAsync(s.LotId));
            using var ms = new MemoryStream();
            await content.GetStream().CopyToAsync(ms);
            using var doc = JsonDocument.Parse(ms.ToArray());

            var feature = doc.RootElement.GetProperty("features")[0];
            var geometry = feature.GetProperty("geometry");
            geometry.GetProperty("type").GetString().ShouldBe("Polygon");
            var first = geometry.GetProperty("coordinates")[0][0];
            first[0].GetDouble().ShouldBe(108.0); // lon
            first[1].GetDouble().ShouldBe(12.0);  // lat
            feature.GetProperty("properties").GetProperty("ProductionPlace").GetString().ShouldBe(s.GardenId.ToString());
            feature.GetProperty("properties").GetProperty("Area").GetDecimal().ShouldBeGreaterThan(0m);
        }
    }

    [Fact]
    public async Task GeoJson_Of_Lot_With_Blocker_Still_Exports_As_Not_Ready()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var s = await SeedAsync("G3", lat: null, lon: null, harvest: false);
            var content = await WithUnitOfWorkAsync(() => _lots.GetEudrGeoJsonAsync(s.LotId));
            using var ms = new MemoryStream();
            await content.GetStream().CopyToAsync(ms);
            using var doc = JsonDocument.Parse(ms.ToArray());

            doc.RootElement.GetProperty("readiness").GetString().ShouldBe("NOT_READY");
            var codes = doc.RootElement.GetProperty("readinessIssues").EnumerateArray().Select(e => e.GetString()).ToList();
            codes.ShouldContain(EudrIssueCodes.GardenNoLocation);
            codes.ShouldContain(EudrIssueCodes.MissingHarvestDate);
            doc.RootElement.GetProperty("features")[0].GetProperty("geometry").ValueKind.ShouldBe(JsonValueKind.Null);
        }
    }
}
