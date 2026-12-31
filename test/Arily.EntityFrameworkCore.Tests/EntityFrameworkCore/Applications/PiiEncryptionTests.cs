using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Crm.Farmers;
using Arily.Privacy;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.EntityFrameworkCore;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class PiiEncryptionTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly IRepository<Customer, Guid> _customers;
    private readonly IRepository<FarmerGarden, Guid> _gardens;
    private readonly IAsyncQueryableExecuter AsyncExecuter;
    private readonly IFarmerAppService _farmerAppService;
    private readonly IDbContextProvider<ArilyDbContext> _dbProvider;

    public PiiEncryptionTests()
    {
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _customers = GetRequiredService<IRepository<Customer, Guid>>();
        _gardens = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        AsyncExecuter = GetRequiredService<IAsyncQueryableExecuter>();
        _farmerAppService = GetRequiredService<IFarmerAppService>();
        _dbProvider = GetRequiredService<IDbContextProvider<ArilyDbContext>>();
    }

    private async Task<string?> RawAsync(string table, string column, Guid id)
    {
        string? value = null;
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await _dbProvider.GetDbContextAsync();
            value = (await db.Database
                .SqlQueryRaw<string>($"SELECT \"{column}\" AS \"Value\" FROM \"{table}\" WHERE \"Id\" = {{0}}", id)
                .ToListAsync()).SingleOrDefault();
        });
        return value;
    }

    private async Task ExecAsync(string sql, params object[] args)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await _dbProvider.GetDbContextAsync();
            await db.Database.ExecuteSqlRawAsync(sql, args);
        });
    }

    [Fact]
    public async Task Farmer_phone_and_address_are_encrypted_in_db_and_read_back_in_clear()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _farmers.InsertAsync(new Farmer(id, null, "PII-" + id.ToString("N")[..8], "Nguyen Pii", "0912345678")
            {
                Address = "12 Nguyen Hue"
            });
        });

        var rawPhone = await RawAsync("AppFarmers", "PhoneNumber", id);
        rawPhone.ShouldNotBeNull();
        rawPhone.ShouldStartWith("enc:v1:");
        rawPhone.ShouldNotContain("0912345678");
        (await RawAsync("AppFarmers", "Address", id))!.ShouldStartWith("enc:v1:");

        var hash = await RawAsync("AppFarmers", "PhoneHash", id);
        hash.ShouldNotBeNull();
        hash.Length.ShouldBe(64);

        await WithUnitOfWorkAsync(async () =>
        {
            var loaded = await _farmers.GetAsync(id);
            loaded.PhoneNumber.ShouldBe("0912345678");
            loaded.Address.ShouldBe("12 Nguyen Hue");
        });
    }

    // W-18 #2: 500 ký tự tiếng Việt có dấu (tối đa của DTO) cho bản mã ≈ 2700 ký tự.
    private static readonly string LongVietnameseAddress =
        string.Concat(Enumerable.Repeat("Ấp Đường Ổi, xã Phước Hữu ", 20))[..500];

    [Fact]
    public async Task Farmer_with_500_char_vietnamese_address_round_trips()
    {
        LongVietnameseAddress.Length.ShouldBe(500);
        System.Text.Encoding.UTF8.GetByteCount(LongVietnameseAddress).ShouldBeGreaterThan(PiiColumns.MaxLength);

        var created = await _farmerAppService.CreateAsync(new CreateUpdateFarmerDto
        {
            Code = "PIIL-" + Guid.NewGuid().ToString("N")[..8],
            FullName = "Nguyễn Văn Dài",
            PhoneNumber = "0912000500",
            Address = LongVietnameseAddress,
        });

        var raw = await RawAsync("AppFarmers", "Address", created.Id);
        raw!.ShouldStartWith("enc:v1:");
        raw.Length.ShouldBeGreaterThan(PiiColumns.MaxLength);

        (await _farmerAppService.GetAsync(created.Id)).Address.ShouldBe(LongVietnameseAddress);
    }

    [Fact]
    public async Task Customer_with_500_char_vietnamese_address_round_trips()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _customers.InsertAsync(new Customer(id, null, "PIIL-" + id.ToString("N")[..8], "Khách Dài")
            {
                Address = LongVietnameseAddress
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            (await _customers.GetAsync(id)).Address.ShouldBe(LongVietnameseAddress);
        });
    }

    [Theory]
    [InlineData(typeof(Farmer), nameof(Farmer.Address))]
    [InlineData(typeof(Customer), nameof(Customer.Address))]
    [InlineData(typeof(FarmerGarden), nameof(FarmerGarden.BoundaryGeoJson))]
    public async Task Long_encrypted_columns_are_text_without_max_length(Type entity, string property)
    {
        // SQLite không giới hạn độ dài, nên kiểm metadata model (cái sinh migration cho PostgreSQL).
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await _dbProvider.GetDbContextAsync();
            var p = db.Model.FindEntityType(entity)!.FindProperty(property)!;
            p.GetMaxLength().ShouldBeNull();
            p.GetColumnType().ShouldBe("text");
        });
    }

    [Fact]
    public async Task Customer_phone_and_address_are_encrypted_in_db_and_have_hash()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _customers.InsertAsync(new Customer(id, null, "C-" + id.ToString("N")[..8], "Cong ty Pii")
            {
                PhoneNumber = "0281234599",
                Address = "1 Le Loi"
            });
        });

        (await RawAsync("AppCustomers", "PhoneNumber", id))!.ShouldStartWith("enc:v1:");
        (await RawAsync("AppCustomers", "Address", id))!.ShouldStartWith("enc:v1:");
        (await RawAsync("AppCustomers", "PhoneHash", id))!.Length.ShouldBe(64);

        await WithUnitOfWorkAsync(async () =>
        {
            var loaded = await _customers.GetAsync(id);
            loaded.PhoneNumber.ShouldBe("0281234599");
            loaded.Address.ShouldBe("1 Le Loi");
        });
    }

    [Fact]
    public async Task Changing_phone_updates_phone_hash()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
            await _farmers.InsertAsync(new Farmer(id, null, "PH-" + id.ToString("N")[..8], "Doi SDT", "0911111111")));
        var before = await RawAsync("AppFarmers", "PhoneHash", id);

        await WithUnitOfWorkAsync(async () =>
        {
            var f = await _farmers.GetAsync(id);
            f.PhoneNumber = "+84 922 222 222";
            await _farmers.UpdateAsync(f);
        });

        var after = await RawAsync("AppFarmers", "PhoneHash", id);
        after.ShouldNotBe(before);
        after.ShouldBe(PiiProtectorAccessor.Required.BlindIndex("0922222222"));
    }

    [Theory]
    [InlineData("0933333333")]
    [InlineData("+84933333333")]
    [InlineData("84 933 333 333")]
    public async Task Exact_phone_search_finds_farmer_in_any_format(string filter)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
            await _farmers.InsertAsync(new Farmer(id, null, "SR-" + id.ToString("N")[..8], "Tim Theo SDT", "0933333333")));

        var result = await _farmerAppService.GetListAsync(new GetFarmerListInput { Filter = filter });

        result.Items.Select(x => x.Id).ShouldContain(id);
    }

    [Fact]
    public async Task Partial_phone_no_longer_matches_but_exact_does_not_match_other_numbers()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
            await _farmers.InsertAsync(new Farmer(id, null, "PP-" + id.ToString("N")[..8], "Khong khop", "0944444444")));

        var other = await _farmerAppService.GetListAsync(new GetFarmerListInput { Filter = "0944444445" });
        other.Items.Select(x => x.Id).ShouldNotContain(id);
    }

    [Fact]
    public async Task Seed_contributor_encrypts_plaintext_rows_and_is_idempotent()
    {
        var farmerId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _farmers.InsertAsync(new Farmer(farmerId, null, "SD-" + farmerId.ToString("N")[..8], "Du lieu cu", "0955555555"));
            await _customers.InsertAsync(new Customer(customerId, null, "SC-" + customerId.ToString("N")[..8], "KH cu"));
        });

        // Giả lập dữ liệu trước P1-11: SĐT/địa chỉ dạng rõ, chưa có PhoneHash.
        await ExecAsync(
            "UPDATE \"AppFarmers\" SET \"PhoneNumber\" = '0955555555', \"Address\" = '5 Tran Phu', \"PhoneHash\" = NULL WHERE \"Id\" = {0}",
            farmerId);
        await ExecAsync(
            "UPDATE \"AppCustomers\" SET \"PhoneNumber\" = '0281234577', \"Address\" = '7 Hai Ba Trung', \"PhoneHash\" = NULL WHERE \"Id\" = {0}",
            customerId);
        (await RawAsync("AppFarmers", "PhoneNumber", farmerId)).ShouldBe("0955555555");

        var seeder = GetRequiredService<PiiDataSeedContributor>();
        await seeder.SeedAsync(new DataSeedContext());

        (await RawAsync("AppFarmers", "PhoneNumber", farmerId))!.ShouldStartWith("enc:v1:");
        (await RawAsync("AppFarmers", "Address", farmerId))!.ShouldStartWith("enc:v1:");
        (await RawAsync("AppFarmers", "PhoneHash", farmerId)).ShouldBe(PiiProtectorAccessor.Required.BlindIndex("0955555555"));
        (await RawAsync("AppCustomers", "PhoneNumber", customerId))!.ShouldStartWith("enc:v1:");
        (await RawAsync("AppCustomers", "PhoneHash", customerId)).ShouldBe(PiiProtectorAccessor.Required.BlindIndex("0281234577"));

        await WithUnitOfWorkAsync(async () =>
        {
            var f = await _farmers.GetAsync(farmerId);
            f.PhoneNumber.ShouldBe("0955555555");
            f.Address.ShouldBe("5 Tran Phu");
        });

        // Chạy lần 2: không đổi bản mã (không mã hoá lại dòng đã xong).
        var cipher = await RawAsync("AppFarmers", "PhoneNumber", farmerId);
        await seeder.SeedAsync(new DataSeedContext());
        (await RawAsync("AppFarmers", "PhoneNumber", farmerId)).ShouldBe(cipher);
    }

    private const string Square =
        "{\"type\":\"Polygon\",\"coordinates\":[[[105.8,10.0],[105.801,10.0],[105.801,10.001],[105.8,10.001],[105.8,10.0]]]}";

    private async Task<(Guid FarmerId, Guid GardenId)> InsertFarmerAndGardenAsync(
        double? farmerLat, double? farmerLon, double? gardenLat, double? gardenLon, bool boundary)
    {
        var farmerId = Guid.NewGuid();
        var gardenId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _farmers.InsertAsync(new Farmer(farmerId, null, "GE-" + farmerId.ToString("N")[..8], "Toa do", "0966666666")
            {
                Latitude = farmerLat,
                Longitude = farmerLon
            });
            var garden = new FarmerGarden(gardenId, null, farmerId, Guid.NewGuid(), "Vuon toa do");
            if (boundary) garden.SetBoundary(Square);
            garden.Latitude = gardenLat;
            garden.Longitude = gardenLon;
            await _gardens.InsertAsync(garden);
        });
        return (farmerId, gardenId);
    }

    [Fact]
    public async Task Garden_and_farmer_coordinates_and_polygon_are_encrypted_and_read_back_exactly()
    {
        var (farmerId, gardenId) = await InsertFarmerAndGardenAsync(
            10.762622123456, 106.660172654321, 12.123456789, 108.654321987, boundary: true);

        foreach (var (table, column, id) in new[]
        {
            ("AppFarmers", "Latitude", farmerId), ("AppFarmers", "Longitude", farmerId),
            ("AppFarmerGardens", "Latitude", gardenId), ("AppFarmerGardens", "Longitude", gardenId),
            ("AppFarmerGardens", "BoundaryGeoJson", gardenId)
        })
        {
            var raw = await RawAsync(table, column, id);
            raw.ShouldNotBeNull();
            raw.ShouldStartWith("enc:v1:");
        }

        var rawLat = await RawAsync("AppFarmerGardens", "Latitude", gardenId);
        rawLat!.ShouldNotContain("12.1234");
        (await RawAsync("AppFarmerGardens", "BoundaryGeoJson", gardenId))!.ShouldNotContain("105.8");

        await WithUnitOfWorkAsync(async () =>
        {
            var farmer = await _farmers.GetAsync(farmerId);
            farmer.Latitude.ShouldBe(10.762622123456);
            farmer.Longitude.ShouldBe(106.660172654321);

            var garden = await _gardens.GetAsync(gardenId);
            garden.Latitude.ShouldBe(12.123456789);
            garden.Longitude.ShouldBe(108.654321987);
            garden.BoundaryGeoJson.ShouldNotBeNull();
            garden.BoundaryGeoJson.ShouldContain("105.801");
            garden.BoundaryAreaHectare.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task Null_coordinates_stay_null_and_null_checks_still_work_in_sql()
    {
        var (_, gardenId) = await InsertFarmerAndGardenAsync(null, null, null, 108.5, boundary: false);

        (await RawAsync("AppFarmerGardens", "Latitude", gardenId)).ShouldBeNull();
        (await RawAsync("AppFarmerGardens", "BoundaryGeoJson", gardenId)).ShouldBeNull();
        (await RawAsync("AppFarmerGardens", "Longitude", gardenId))!.ShouldStartWith("enc:v1:");

        await WithUnitOfWorkAsync(async () =>
        {
            var q = await _gardens.GetQueryableAsync();
            var missing = await AsyncExecuter.ToListAsync(
                q.Where(g => g.Id == gardenId && (g.Latitude == null || g.BoundaryGeoJson == null)));
            missing.Count.ShouldBe(1);
            missing[0].Latitude.ShouldBeNull();
            missing[0].Longitude.ShouldBe(108.5);

            var hasPoint = await AsyncExecuter.CountAsync(
                q.Where(g => g.Id == gardenId && g.Latitude != null && g.Longitude != null));
            hasPoint.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Legacy_plaintext_coordinates_are_readable_then_encrypted_by_seed_and_seed_is_idempotent()
    {
        var (farmerId, gardenId) = await InsertFarmerAndGardenAsync(1, 2, 3, 4, boundary: true);

        // Giả lập dữ liệu trước P1-11c: toạ độ là số thô, polygon là JSON thô.
        await ExecAsync("UPDATE \"AppFarmers\" SET \"Latitude\" = '10.5', \"Longitude\" = '106.25' WHERE \"Id\" = {0}", farmerId);
        await ExecAsync(
            "UPDATE \"AppFarmerGardens\" SET \"Latitude\" = '11.5', \"Longitude\" = '107.25', \"BoundaryGeoJson\" = {1} WHERE \"Id\" = {0}",
            gardenId, Square);
        (await RawAsync("AppFarmerGardens", "Latitude", gardenId)).ShouldBe("11.5");

        // Bản thô vẫn đọc được trước khi chạy seed.
        await WithUnitOfWorkAsync(async () =>
        {
            var garden = await _gardens.GetAsync(gardenId);
            garden.Latitude.ShouldBe(11.5);
            garden.Longitude.ShouldBe(107.25);
            garden.BoundaryGeoJson.ShouldBe(Square);
            (await _farmers.GetAsync(farmerId)).Latitude.ShouldBe(10.5);
        });

        var seeder = GetRequiredService<PiiDataSeedContributor>();
        await seeder.SeedAsync(new DataSeedContext());

        foreach (var column in new[] { "Latitude", "Longitude" })
        {
            (await RawAsync("AppFarmers", column, farmerId))!.ShouldStartWith("enc:v1:");
            (await RawAsync("AppFarmerGardens", column, gardenId))!.ShouldStartWith("enc:v1:");
        }
        (await RawAsync("AppFarmerGardens", "BoundaryGeoJson", gardenId))!.ShouldStartWith("enc:v1:");

        await WithUnitOfWorkAsync(async () =>
        {
            var garden = await _gardens.GetAsync(gardenId);
            garden.Latitude.ShouldBe(11.5);
            garden.Longitude.ShouldBe(107.25);
            garden.BoundaryGeoJson.ShouldBe(Square);
            var farmer = await _farmers.GetAsync(farmerId);
            farmer.Latitude.ShouldBe(10.5);
            farmer.Longitude.ShouldBe(106.25);
        });

        // Chạy lần 2: không đổi bản mã.
        var cipherLat = await RawAsync("AppFarmerGardens", "Latitude", gardenId);
        var cipherPoly = await RawAsync("AppFarmerGardens", "BoundaryGeoJson", gardenId);
        await seeder.SeedAsync(new DataSeedContext());
        (await RawAsync("AppFarmerGardens", "Latitude", gardenId)).ShouldBe(cipherLat);
        (await RawAsync("AppFarmerGardens", "BoundaryGeoJson", gardenId)).ShouldBe(cipherPoly);
    }
}
