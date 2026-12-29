using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Arily.Crm.FarmerGardens;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class FarmerGardenMissingLocationTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Phone = "0987654321";
    private const string Square =
        "{\"type\":\"Polygon\",\"coordinates\":[[[105.8,10.0],[105.801,10.0],[105.801,10.001],[105.8,10.001],[105.8,10.0]]]}";

    private readonly IFarmerGardenAppService _service;
    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly IRepository<FarmerGarden, Guid> _gardens;

    public FarmerGardenMissingLocationTests()
    {
        _service = GetRequiredService<IFarmerGardenAppService>();
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _gardens = GetRequiredService<IRepository<FarmerGarden, Guid>>();
    }

    private async Task<Guid> SeedFarmerAsync()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _farmers.InsertAsync(new Farmer(id, null, "F-" + id.ToString("N")[..10], "Nguyen Van A", Phone)
            {
                Address = "So 1 duong Bi Mat"
            });
        });
        return id;
    }

    private async Task<Guid> SeedGardenAsync(Guid farmerId, Guid categoryId, string name,
        double? lat, double? lng, bool boundary, CommonStatus status = CommonStatus.Active)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            var g = new FarmerGarden(id, null, farmerId, categoryId, name)
            {
                Latitude = lat,
                Longitude = lng,
                Status = status
            };
            if (boundary) g.SetBoundary(Square);
            // SetBoundary tự gán tâm khi thiếu; khôi phục giá trị test muốn
            g.Latitude = lat;
            g.Longitude = lng;
            await _gardens.InsertAsync(g);
        });
        return id;
    }

    private static GetMissingLocationGardensInput Input(Guid category) =>
        new() { ProductCategoryId = category, MaxResultCount = 50 };

    [Fact]
    public async Task Lists_Only_Active_Gardens_Missing_Point_Or_Boundary()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        var complete = await SeedGardenAsync(farmer, cat, "complete", 10, 105, true);
        var noPoint = await SeedGardenAsync(farmer, cat, "no-point", null, null, true);
        var noLat = await SeedGardenAsync(farmer, cat, "no-lat", null, 105, true);
        var noLng = await SeedGardenAsync(farmer, cat, "no-lng", 10, null, true);
        var noBoundary = await SeedGardenAsync(farmer, cat, "no-boundary", 10, 105, false);
        var neither = await SeedGardenAsync(farmer, cat, "neither", null, null, false);
        var inactive = await SeedGardenAsync(farmer, cat, "inactive", null, null, false, CommonStatus.Inactive);

        var result = await WithUnitOfWorkAsync(() => _service.GetMissingLocationListAsync(Input(cat)));

        var ids = result.Items.Select(x => x.GardenId).ToList();
        ids.ShouldContain(noPoint);
        ids.ShouldContain(noLat);
        ids.ShouldContain(noLng);
        ids.ShouldContain(noBoundary);
        ids.ShouldContain(neither);
        ids.ShouldNotContain(complete);
        ids.ShouldNotContain(inactive);
        result.TotalCount.ShouldBe(5);

        var byId = result.Items.ToDictionary(x => x.GardenId);
        byId[noPoint].HasPoint.ShouldBeFalse();
        byId[noPoint].HasBoundary.ShouldBeTrue();
        byId[noLat].HasPoint.ShouldBeFalse();
        byId[noLng].HasPoint.ShouldBeFalse();
        byId[noBoundary].HasPoint.ShouldBeTrue();
        byId[noBoundary].HasBoundary.ShouldBeFalse();
        byId[neither].HasPoint.ShouldBeFalse();
        byId[neither].HasBoundary.ShouldBeFalse();
    }

    [Fact]
    public async Task Filters_By_ProductCategory()
    {
        var farmer = await SeedFarmerAsync();
        var catA = Guid.NewGuid();
        var catB = Guid.NewGuid();
        var a = await SeedGardenAsync(farmer, catA, "a", null, null, false);
        var b = await SeedGardenAsync(farmer, catB, "b", null, null, false);

        var result = await WithUnitOfWorkAsync(() => _service.GetMissingLocationListAsync(Input(catA)));

        result.Items.Select(x => x.GardenId).ShouldBe(new[] { a });
        result.Items.ShouldNotContain(x => x.GardenId == b);
    }

    [Fact]
    public async Task Paginates_And_Returns_Total()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        for (var i = 0; i < 5; i++)
            await SeedGardenAsync(farmer, cat, "g" + i, null, null, false);

        var page = await WithUnitOfWorkAsync(() => _service.GetMissingLocationListAsync(
            new GetMissingLocationGardensInput { ProductCategoryId = cat, SkipCount = 2, MaxResultCount = 2 }));

        page.TotalCount.ShouldBe(5);
        page.Items.Count.ShouldBe(2);
        page.Items.Select(x => x.GardenName).ShouldBe(new[] { "g2", "g3" });
    }

    [Fact]
    public async Task Returns_Farmer_Code_And_Name_But_Never_Phone_Or_Address()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        await SeedGardenAsync(farmer, cat, "x", null, null, false);

        var result = await WithUnitOfWorkAsync(() => _service.GetMissingLocationListAsync(Input(cat)));

        var row = result.Items.Single();
        row.FarmerId.ShouldBe(farmer);
        row.FarmerCode.ShouldStartWith("F-");
        row.FarmerName.ShouldBe("Nguyen Van A");

        var json = JsonSerializer.Serialize(result);
        json.ShouldNotContain(Phone);
        json.ShouldNotContain("Bi Mat");
        typeof(MissingLocationGardenDto).GetProperties().Select(p => p.Name.ToLowerInvariant())
            .ShouldNotContain(n => n.Contains("phone") || n.Contains("address"));
    }

    [Fact]
    public async Task Create_And_Update_Persist_Boundary_And_Area()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();

        var created = await WithUnitOfWorkAsync(() => _service.CreateAsync(farmer, new CreateUpdateFarmerGardenDto
        {
            ProductCategoryId = cat,
            GardenName = "co ranh gioi",
            BoundaryGeoJson = Square
        }));

        created.BoundaryAreaHectare.ShouldNotBeNull();
        created.BoundaryAreaHectare!.Value.ShouldBeGreaterThan(0m);
        created.Latitude.ShouldNotBeNull();
        created.Longitude.ShouldNotBeNull();

        // Update không gửi boundary: giữ nguyên
        var kept = await WithUnitOfWorkAsync(() => _service.UpdateAsync(farmer, created.Id, new CreateUpdateFarmerGardenDto
        {
            ProductCategoryId = cat,
            GardenName = "doi ten",
            Latitude = created.Latitude,
            Longitude = created.Longitude,
            BoundaryGeoJson = null
        }));
        kept.GardenName.ShouldBe("doi ten");
        kept.BoundaryGeoJson.ShouldBe(created.BoundaryGeoJson);
        kept.BoundaryAreaHectare.ShouldBe(created.BoundaryAreaHectare);

        var savedKept = await WithUnitOfWorkAsync(() => _gardens.GetAsync(created.Id));
        savedKept.BoundaryGeoJson.ShouldNotBeNull();
        savedKept.BoundaryAreaHectare.ShouldNotBeNull();

        // ClearBoundary=true: xoá
        var cleared = await WithUnitOfWorkAsync(() => _service.UpdateAsync(farmer, created.Id, new CreateUpdateFarmerGardenDto
        {
            ProductCategoryId = cat,
            GardenName = "doi ten",
            Latitude = created.Latitude,
            Longitude = created.Longitude,
            ClearBoundary = true
        }));
        cleared.BoundaryGeoJson.ShouldBeNull();
        cleared.BoundaryAreaHectare.ShouldBeNull();

        var saved = await WithUnitOfWorkAsync(() => _gardens.GetAsync(created.Id));
        saved.BoundaryGeoJson.ShouldBeNull();
        saved.BoundaryAreaHectare.ShouldBeNull();
    }

    [Fact]
    public async Task Update_With_New_Boundary_Replaces_Old_One()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        var created = await WithUnitOfWorkAsync(() => _service.CreateAsync(farmer, new CreateUpdateFarmerGardenDto
        {
            ProductCategoryId = cat, GardenName = "g", BoundaryGeoJson = Square
        }));

        var bigger = "{\"type\":\"Polygon\",\"coordinates\":[[[105.8,10.0],[105.802,10.0],[105.802,10.002],[105.8,10.002],[105.8,10.0]]]}";
        var updated = await WithUnitOfWorkAsync(() => _service.UpdateAsync(farmer, created.Id, new CreateUpdateFarmerGardenDto
        {
            ProductCategoryId = cat, GardenName = "g", Latitude = created.Latitude, Longitude = created.Longitude,
            BoundaryGeoJson = bigger
        }));

        updated.BoundaryAreaHectare!.Value.ShouldBeGreaterThan(created.BoundaryAreaHectare!.Value);
    }

    private static async Task<(string Text, byte[] Bytes, string? FileName, string? ContentType)> ReadAsync(
        Volo.Abp.Content.IRemoteStreamContent content)
    {
        using var ms = new System.IO.MemoryStream();
        await content.GetStream().CopyToAsync(ms);
        var bytes = ms.ToArray();
        return (System.Text.Encoding.UTF8.GetString(bytes), bytes, content.FileName, content.ContentType);
    }

    [Fact]
    public async Task Export_Csv_Has_Bom_Header_Escaping_And_No_Phone()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<ProductCategory, Guid>>()
                .InsertAsync(new ProductCategory(cat, null, "SR-" + cat.ToString("N")[..8], "Sau Rieng Ri6"));
        });
        await SeedGardenAsync(farmer, cat, "Vuon, \"Sau Rieng\"", null, null, false);
        await SeedGardenAsync(farmer, cat, "=HYPERLINK(\"http://x\")", 10, 105, false);
        await SeedGardenAsync(farmer, cat, "Vuon day du", 10, 105, true);
        await SeedGardenAsync(farmer, cat, "Vuon ngung", null, null, false, CommonStatus.Inactive);

        var content = await WithUnitOfWorkAsync(() => _service.ExportMissingLocationCsvAsync(Input(cat)));
        var (text, bytes, fileName, contentType) = await ReadAsync(content);

        bytes.Take(3).ToArray().ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        contentType.ShouldBe("text/csv");
        fileName.ShouldMatch(@"^vuon-thieu-toa-do-\d{8}\.csv$");

        var body = text.TrimStart('﻿');
        var lines = body.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldBe("Mã nông dân,Tên nông dân,Tên vườn,Danh mục,Có điểm,Có ranh giới");
        lines.Length.ShouldBe(3); // header + 2 vườn thiếu (đủ dữ liệu và Inactive bị loại)

        body.ShouldContain("\"Vuon, \"\"Sau Rieng\"\"\"");           // escape dấu phẩy và ngoặc kép
        body.ShouldContain("\"'=HYPERLINK(\"\"http://x\"\")\"");      // chặn CSV injection (+ escape vì có " và ,)
        body.ShouldNotContain(",=HYPERLINK");
        body.ShouldNotContain("Vuon day du");
        body.ShouldNotContain("Vuon ngung");
        body.ShouldContain(",Sau Rieng Ri6,");                        // in tên danh mục
        body.ShouldNotContain(cat.ToString());                        // không in GUID
        body.ShouldContain(",Chưa,Chưa");
        body.ShouldContain(",Có,Chưa");
        body.ShouldNotContain(Phone);
        body.ShouldNotContain("Bi Mat");
    }

    [Fact]
    public async Task Export_Csv_Prefixes_Injection_Chars_And_Handles_Newline()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        await SeedGardenAsync(farmer, cat, "+cmd", null, null, false);
        await SeedGardenAsync(farmer, cat, "-cmd", null, null, false);
        await SeedGardenAsync(farmer, cat, "@cmd", null, null, false);
        await SeedGardenAsync(farmer, cat, "dong1\ndong2", null, null, false);

        var content = await WithUnitOfWorkAsync(() => _service.ExportMissingLocationCsvAsync(Input(cat)));
        var (text, _, _, _) = await ReadAsync(content);

        text.ShouldContain(",'+cmd,");
        text.ShouldContain(",'-cmd,");
        text.ShouldContain(",'@cmd,");
        text.ShouldContain("\"dong1\ndong2\"");
    }

    [Fact]
    public async Task Export_Csv_Ignores_Paging()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        for (var i = 0; i < 4; i++)
            await SeedGardenAsync(farmer, cat, "p" + i, null, null, false);

        var content = await WithUnitOfWorkAsync(() => _service.ExportMissingLocationCsvAsync(
            new GetMissingLocationGardensInput { ProductCategoryId = cat, SkipCount = 3, MaxResultCount = 1 }));
        var (text, _, _, _) = await ReadAsync(content);

        text.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(5);
    }

    [Fact]
    public async Task Create_With_Bad_Boundary_Throws_Business_Exception()
    {
        var farmer = await SeedFarmerAsync();

        var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
            _service.CreateAsync(farmer, new CreateUpdateFarmerGardenDto
            {
                ProductCategoryId = Guid.NewGuid(),
                GardenName = "bad",
                BoundaryGeoJson = "{\"type\":\"Point\",\"coordinates\":[1,2]}"
            })));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.GardenBoundaryNotPolygon);
    }
}
