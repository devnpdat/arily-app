using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Crm.Farmers;
using Arily.Privacy;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>W-06: job mã hoá lại PII từ khoá đã nghỉ (<see cref="PiiTestKeys.RetiredKeyId"/>) sang khoá hiện tại.</summary>
public class PiiReEncryptionTests : ArilyEntityFrameworkCoreTestBase
{
    private const string Square =
        "{\"type\":\"Polygon\",\"coordinates\":[[[105.8,10.0],[105.801,10.0],[105.801,10.001],[105.8,10.001],[105.8,10.0]]]}";

    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly IRepository<Customer, Guid> _customers;
    private readonly IRepository<FarmerGarden, Guid> _gardens;
    private readonly IDbContextProvider<ArilyDbContext> _dbProvider;
    private readonly ICurrentTenant _currentTenant;
    private readonly PiiReEncryptionService _service;
    private readonly PiiProtector _retired = PiiTestKeys.CreateRetiredProtector();
    private readonly string _currentPrefix;
    private readonly string _retiredPrefix = PiiProtector.Prefix + PiiTestKeys.RetiredKeyId + ":";

    public PiiReEncryptionTests()
    {
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _customers = GetRequiredService<IRepository<Customer, Guid>>();
        _gardens = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _dbProvider = GetRequiredService<IDbContextProvider<ArilyDbContext>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _service = GetRequiredService<PiiReEncryptionService>();
        _currentPrefix = PiiProtector.Prefix + GetRequiredService<PiiKeyRing>().CurrentKeyId + ":";
    }

    private async Task<string?> RawAsync(string table, string column, Guid id)
    {
        string? value = null;
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await _dbProvider.GetDbContextAsync();
            value = (await db.Database
                .SqlQueryRaw<string>($"SELECT CAST(\"{column}\" AS TEXT) AS \"Value\" FROM \"{table}\" WHERE \"Id\" = {{0}}", id)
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

    private string Old(string plain) => _retired.Protect(plain)!;

    /// <summary>Tạo farmer (tenant riêng) + vườn + khách hàng, rồi ghi đè cột PII bằng bản mã của khoá cũ.</summary>
    private async Task<(Guid FarmerId, Guid GardenId, Guid CustomerId)> SeedOldKeyDataAsync()
    {
        var tenantId = Guid.NewGuid();
        var farmerId = Guid.NewGuid();
        var gardenId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _farmers.InsertAsync(new Farmer(farmerId, tenantId, "RE-" + farmerId.ToString("N")[..8], "Khoa cu", "0977777777")
                {
                    Address = "9 Pasteur",
                    Latitude = 10.5,
                    Longitude = 106.25
                });
                var garden = new FarmerGarden(gardenId, tenantId, farmerId, Guid.NewGuid(), "Vuon khoa cu");
                garden.SetBoundary(Square);
                garden.Latitude = 11.5;
                garden.Longitude = 107.25;
                await _gardens.InsertAsync(garden);
                await _customers.InsertAsync(new Customer(customerId, tenantId, "RC-" + customerId.ToString("N")[..8], "KH khoa cu")
                {
                    PhoneNumber = "0281234566",
                    Address = "3 Dong Khoi"
                });
            });
        }

        await ExecAsync(
            "UPDATE \"AppFarmers\" SET \"PhoneNumber\" = {1}, \"Address\" = {2}, \"Latitude\" = {3}, \"Longitude\" = {4} WHERE \"Id\" = {0}",
            farmerId, Old("0977777777"), Old("9 Pasteur"), Old("10.5"), Old("106.25"));
        await ExecAsync(
            "UPDATE \"AppFarmerGardens\" SET \"Latitude\" = {1}, \"Longitude\" = {2}, \"BoundaryGeoJson\" = {3} WHERE \"Id\" = {0}",
            gardenId, Old("11.5"), Old("107.25"), Old(Square));
        await ExecAsync(
            "UPDATE \"AppCustomers\" SET \"PhoneNumber\" = {1}, \"Address\" = {2} WHERE \"Id\" = {0}",
            customerId, Old("0281234566"), Old("3 Dong Khoi"));

        return (farmerId, gardenId, customerId);
    }

    private static readonly (string Table, string[] Columns)[] Layout =
    {
        ("AppFarmers", new[] { "PhoneNumber", "Address", "Latitude", "Longitude" }),
        ("AppFarmerGardens", new[] { "Latitude", "Longitude", "BoundaryGeoJson" }),
        ("AppCustomers", new[] { "PhoneNumber", "Address" })
    };

    private Guid IdFor(string table, (Guid FarmerId, Guid GardenId, Guid CustomerId) ids) => table switch
    {
        "AppFarmers" => ids.FarmerId,
        "AppFarmerGardens" => ids.GardenId,
        _ => ids.CustomerId
    };

    [Fact]
    public async Task Run_reencrypts_old_kid_data_to_current_key_for_any_tenant_and_keeps_phone_hash()
    {
        var ids = await SeedOldKeyDataAsync();
        var farmerHash = await RawAsync("AppFarmers", "PhoneHash", ids.FarmerId);
        var customerHash = await RawAsync("AppCustomers", "PhoneHash", ids.CustomerId);
        (await RawAsync("AppFarmers", "PhoneNumber", ids.FarmerId))!.ShouldStartWith(_retiredPrefix);

        // Gọi ngoài tenant (host) nhưng vẫn phải xử lý bản ghi của tenant khác.
        var result = await _service.RunAsync(dryRun: false, batchSize: 1);

        result.DryRun.ShouldBeFalse();
        result.Counts[PiiEncryptedTable.Farmers].ShouldBe(1);
        result.Counts[PiiEncryptedTable.FarmerGardens].ShouldBe(1);
        result.Counts[PiiEncryptedTable.Customers].ShouldBe(1);

        foreach (var (table, columns) in Layout)
        foreach (var column in columns)
        {
            var raw = await RawAsync(table, column, IdFor(table, ids));
            raw.ShouldNotBeNull();
            raw.ShouldStartWith(_currentPrefix);
        }

        // Blind index giữ nguyên.
        (await RawAsync("AppFarmers", "PhoneHash", ids.FarmerId)).ShouldBe(farmerHash);
        (await RawAsync("AppCustomers", "PhoneHash", ids.CustomerId)).ShouldBe(customerHash);

        // Đọc lại bằng khoá hiện tại cho đúng bản rõ.
        var current = GetRequiredService<IPiiProtector>();
        current.Unprotect(await RawAsync("AppFarmers", "PhoneNumber", ids.FarmerId)).ShouldBe("0977777777");
        current.Unprotect(await RawAsync("AppFarmerGardens", "BoundaryGeoJson", ids.GardenId)).ShouldBe(Square);

        await WithUnitOfWorkAsync(async () =>
        {
            var db = await _dbProvider.GetDbContextAsync();
            var farmer = await db.Farmers.IgnoreQueryFilters().SingleAsync(x => x.Id == ids.FarmerId);
            farmer.PhoneNumber.ShouldBe("0977777777");
            farmer.Address.ShouldBe("9 Pasteur");
            farmer.Latitude.ShouldBe(10.5);
            farmer.Longitude.ShouldBe(106.25);

            var garden = await db.FarmerGardens.IgnoreQueryFilters().SingleAsync(x => x.Id == ids.GardenId);
            garden.Latitude.ShouldBe(11.5);
            garden.Longitude.ShouldBe(107.25);
            garden.BoundaryGeoJson.ShouldBe(Square);

            var customer = await db.Customers.IgnoreQueryFilters().SingleAsync(x => x.Id == ids.CustomerId);
            customer.PhoneNumber.ShouldBe("0281234566");
            customer.Address.ShouldBe("3 Dong Khoi");
        });
    }

    [Fact]
    public async Task Second_run_changes_nothing()
    {
        var ids = await SeedOldKeyDataAsync();
        (await _service.RunAsync(dryRun: false)).Total.ShouldBe(3);

        var phone = await RawAsync("AppFarmers", "PhoneNumber", ids.FarmerId);
        var polygon = await RawAsync("AppFarmerGardens", "BoundaryGeoJson", ids.GardenId);

        var second = await _service.RunAsync(dryRun: false);
        second.Total.ShouldBe(0);
        (await _service.RunAsync(dryRun: true)).Total.ShouldBe(0);

        (await RawAsync("AppFarmers", "PhoneNumber", ids.FarmerId)).ShouldBe(phone);
        (await RawAsync("AppFarmerGardens", "BoundaryGeoJson", ids.GardenId)).ShouldBe(polygon);
    }

    [Fact]
    public async Task Dry_run_counts_but_writes_nothing()
    {
        var ids = await SeedOldKeyDataAsync();
        var before = Layout
            .SelectMany(l => l.Columns.Select(c => (l.Table, Column: c)))
            .ToArray();
        var snapshot = new string?[before.Length];
        for (var i = 0; i < before.Length; i++)
            snapshot[i] = await RawAsync(before[i].Table, before[i].Column, IdFor(before[i].Table, ids));

        var result = await _service.RunAsync(dryRun: true);

        result.DryRun.ShouldBeTrue();
        result.Counts[PiiEncryptedTable.Farmers].ShouldBe(1);
        result.Counts[PiiEncryptedTable.FarmerGardens].ShouldBe(1);
        result.Counts[PiiEncryptedTable.Customers].ShouldBe(1);

        for (var i = 0; i < before.Length; i++)
        {
            var raw = await RawAsync(before[i].Table, before[i].Column, IdFor(before[i].Table, ids));
            raw.ShouldBe(snapshot[i]);
            raw!.ShouldStartWith(_retiredPrefix);
        }
    }

    [Fact]
    public async Task Rows_with_only_one_old_column_are_counted_and_plaintext_or_current_rows_are_not()
    {
        var ids = await SeedOldKeyDataAsync();
        (await _service.RunAsync(dryRun: false)).Total.ShouldBe(3);

        // Chỉ một cột toạ độ còn kid cũ: vẫn phải bị bắt.
        await ExecAsync("UPDATE \"AppFarmerGardens\" SET \"Longitude\" = {1} WHERE \"Id\" = {0}", ids.GardenId, Old("107.25"));
        // Bản rõ (dữ liệu trước P1-11) không thuộc job này.
        await ExecAsync("UPDATE \"AppCustomers\" SET \"Address\" = '3 Dong Khoi' WHERE \"Id\" = {0}", ids.CustomerId);

        var dry = await _service.RunAsync(dryRun: true);
        dry.Counts[PiiEncryptedTable.FarmerGardens].ShouldBe(1);
        dry.Counts[PiiEncryptedTable.Farmers].ShouldBe(0);
        dry.Counts[PiiEncryptedTable.Customers].ShouldBe(0);

        (await _service.RunAsync(dryRun: false)).Total.ShouldBe(1);
        (await RawAsync("AppFarmerGardens", "Longitude", ids.GardenId))!.ShouldStartWith(_currentPrefix);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(PiiReEncryptionService.MaxBatchSize + 1)]
    public async Task Invalid_batch_size_is_rejected(int batchSize)
    {
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => _service.RunAsync(dryRun: true, batchSize));
    }
}
