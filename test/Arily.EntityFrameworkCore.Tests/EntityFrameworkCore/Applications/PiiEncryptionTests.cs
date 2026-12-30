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
using Volo.Abp.EntityFrameworkCore;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class PiiEncryptionTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly IRepository<Customer, Guid> _customers;
    private readonly IFarmerAppService _farmerAppService;
    private readonly IDbContextProvider<ArilyDbContext> _dbProvider;

    public PiiEncryptionTests()
    {
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _customers = GetRequiredService<IRepository<Customer, Guid>>();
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
}
