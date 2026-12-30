using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Crm;
using Arily.Crm.FarmerGardens;
using Arily.Enums;
using Arily.Inventory;
using Arily.Inventory.Lots;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Domains;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class GardenCertificationTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IFarmerGardenAppService _gardenService;
    private readonly IGardenCertificationAppService _certService;
    private readonly ILotAppService _lotService;
    private readonly IPurchaseOrderAppService _orderService;
    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly IRepository<FarmerGarden, Guid> _gardens;
    private readonly IRepository<GardenCertification, Guid> _certs;
    private readonly IRepository<Lot, Guid> _lots;
    private readonly IRepository<PurchaseOrder, Guid> _orders;
    private readonly IRepository<WeighingTicket, Guid> _tickets;
    private readonly IRepository<Warehouse, Guid> _warehouses;
    private readonly ICurrentTenant _currentTenant;

    public GardenCertificationTests()
    {
        _gardenService = GetRequiredService<IFarmerGardenAppService>();
        _certService = GetRequiredService<IGardenCertificationAppService>();
        _lotService = GetRequiredService<ILotAppService>();
        _orderService = GetRequiredService<IPurchaseOrderAppService>();
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _gardens = GetRequiredService<IRepository<FarmerGarden, Guid>>();
        _certs = GetRequiredService<IRepository<GardenCertification, Guid>>();
        _lots = GetRequiredService<IRepository<Lot, Guid>>();
        _orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _tickets = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        _warehouses = GetRequiredService<IRepository<Warehouse, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private static DateOnly Today => VietnamDate.Today(DateTime.UtcNow);

    private async Task<Guid> SeedFarmerAsync()
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => _farmers.InsertAsync(
            new Farmer(id, _currentTenant.Id, "F-" + id.ToString("N")[..10], "Nguyen Van A", "0987654321")));
        return id;
    }

    private async Task<Guid> SeedGardenAsync(string name = "Vuon A", string? code = null)
    {
        var farmer = await SeedFarmerAsync();
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            var g = new FarmerGarden(id, _currentTenant.Id, farmer, Guid.NewGuid(), name);
            if (code != null) g.SetGrowingAreaCode(code);
            await _gardens.InsertAsync(g);
        });
        return id;
    }

    private static CreateUpdateGardenCertificationDto Cert(CertificationType type, string no, DateOnly expiry,
        DateOnly? issued = null) =>
        new() { Type = type, CertificateNo = no, ExpiryDate = expiry, IssuedDate = issued };

    private Task<GardenCertificationDto> AddCertAsync(Guid gardenId, CertificationType type, string no, DateOnly expiry) =>
        WithUnitOfWorkAsync(() => _certService.CreateAsync(gardenId, Cert(type, no, expiry)));

    // ---- GrowingAreaCode ----

    [Fact]
    public async Task GrowingAreaCode_Is_Trimmed_And_Uppercased()
    {
        var g = new FarmerGarden(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "x");
        g.SetGrowingAreaCode("  vn-dt/01.a_b ");
        g.GrowingAreaCode.ShouldBe("VN-DT/01.A_B");
        g.SetGrowingAreaCode("   ");
        g.GrowingAreaCode.ShouldBeNull();
    }

    [Theory]
    [InlineData("AB CD")]
    [InlineData("AB#1")]
    [InlineData("Mã-001")]
    public void GrowingAreaCode_Invalid_Chars_Rejected(string code)
    {
        var g = new FarmerGarden(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "x");
        var ex = Should.Throw<BusinessException>(() => g.SetGrowingAreaCode(code));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.GrowingAreaCodeInvalid);
    }

    [Fact]
    public void GrowingAreaCode_Too_Long_Rejected()
    {
        var g = new FarmerGarden(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "x");
        Should.Throw<BusinessException>(() => g.SetGrowingAreaCode(new string('A', 51)))
            .Code.ShouldBe(ArilyDomainErrorCodes.GrowingAreaCodeInvalid);
        g.SetGrowingAreaCode(new string('A', 50));
    }

    [Fact]
    public async Task Update_Null_Keeps_Code_And_Clear_Flag_Removes_It()
    {
        var farmer = await SeedFarmerAsync();
        var cat = Guid.NewGuid();
        var created = await WithUnitOfWorkAsync(() => _gardenService.CreateAsync(farmer,
            new CreateUpdateFarmerGardenDto { ProductCategoryId = cat, GardenName = "V1", GrowingAreaCode = " vn-01 " }));
        created.GrowingAreaCode.ShouldBe("VN-01");

        var kept = await WithUnitOfWorkAsync(() => _gardenService.UpdateAsync(farmer, created.Id,
            new CreateUpdateFarmerGardenDto { ProductCategoryId = cat, GardenName = "V1b" }));
        kept.GrowingAreaCode.ShouldBe("VN-01");

        var cleared = await WithUnitOfWorkAsync(() => _gardenService.UpdateAsync(farmer, created.Id,
            new CreateUpdateFarmerGardenDto { ProductCategoryId = cat, GardenName = "V1b", ClearGrowingAreaCode = true }));
        cleared.GrowingAreaCode.ShouldBeNull();

        await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _gardenService.UpdateAsync(farmer,
            created.Id, new CreateUpdateFarmerGardenDto { ProductCategoryId = cat, GardenName = "V1b", GrowingAreaCode = "a b" })));
    }

    // ---- Certification CRUD ----

    [Fact]
    public async Task Certification_Crud_Duplicate_And_Dates()
    {
        var garden = await SeedGardenAsync();
        var created = await AddCertAsync(garden, CertificationType.VietGAP, "VG-1", Today.AddDays(100));
        created.CertificateNo.ShouldBe("VG-1");

        (await WithUnitOfWorkAsync(() => _certService.GetListAsync(garden))).Items.Count.ShouldBe(1);

        await Should.ThrowAsync<BusinessException>(() =>
            AddCertAsync(garden, CertificationType.VietGAP, "VG-1", Today.AddDays(200)))
            .ContinueWith(t => t.Result.Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationDuplicate));
        // Khác loại cùng số thì được.
        await AddCertAsync(garden, CertificationType.GlobalGAP, "VG-1", Today.AddDays(200));

        // Ngày sai: hết hạn <= cấp.
        var bad = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _certService.CreateAsync(garden,
            Cert(CertificationType.Organic, "O-1", Today.AddDays(10), Today.AddDays(10)))));
        bad.Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationDatesInvalid);
        // Số rỗng.
        var empty = await Should.ThrowAsync<BusinessException>(() =>
            AddCertAsync(garden, CertificationType.Organic, "  ", Today.AddDays(10)));
        empty.Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationNumberInvalid);

        var updated = await WithUnitOfWorkAsync(() => _certService.UpdateAsync(created.Id,
            Cert(CertificationType.VietGAP, "VG-2", Today.AddDays(300), Today.AddDays(-5))));
        updated.CertificateNo.ShouldBe("VG-2");

        await WithUnitOfWorkAsync(() => _certService.DeleteAsync(created.Id));
        (await WithUnitOfWorkAsync(() => _certService.GetListAsync(garden))).Items.Count.ShouldBe(1);
        // Sau khi xoá mềm, được tạo lại cùng số.
        await AddCertAsync(garden, CertificationType.VietGAP, "VG-2", Today.AddDays(50));
    }

    [Fact]
    public async Task Certification_Unknown_Garden_Throws_GardenNotFound()
    {
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            AddCertAsync(Guid.NewGuid(), CertificationType.VietGAP, "X", Today.AddDays(5)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationGardenNotFound);
    }

    // ---- Expiring ----

    [Fact]
    public async Task Expiring_Boundaries_And_Days_Remaining()
    {
        var garden = await SeedGardenAsync("Vuon HH", "VN-HH-01");
        var today = Today;
        var expiredLong = await AddCertAsync(garden, CertificationType.VietGAP, "E-31", today.AddDays(-31));
        var expired30 = await AddCertAsync(garden, CertificationType.VietGAP, "E-30", today.AddDays(-30));
        var expiredYesterday = await AddCertAsync(garden, CertificationType.GlobalGAP, "E-1", today.AddDays(-1));
        var todayCert = await AddCertAsync(garden, CertificationType.Organic, "T-0", today);
        var edge = await AddCertAsync(garden, CertificationType.Other, "N-30", today.AddDays(30));
        var beyond = await AddCertAsync(garden, CertificationType.Other, "N-31", today.AddDays(31));

        var result = await WithUnitOfWorkAsync(() => _certService.GetExpiringAsync(30));
        var byId = result.Items.Where(x => x.FarmerGardenId == garden).ToDictionary(x => x.CertificationId);

        byId.ContainsKey(expiredLong.Id).ShouldBeFalse();
        byId.ContainsKey(beyond.Id).ShouldBeFalse();
        byId[expired30.Id].DaysRemaining.ShouldBe(-30);
        byId[expiredYesterday.Id].DaysRemaining.ShouldBe(-1);
        byId[todayCert.Id].DaysRemaining.ShouldBe(0);
        byId[edge.Id].DaysRemaining.ShouldBe(30);
        byId[edge.Id].GardenName.ShouldBe("Vuon HH");
        byId[edge.Id].GrowingAreaCode.ShouldBe("VN-HH-01");

        var wide = await WithUnitOfWorkAsync(() => _certService.GetExpiringAsync(31));
        wide.Items.Select(x => x.CertificationId).ShouldContain(beyond.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task Expiring_WithinDays_Out_Of_Range_Rejected(int days)
    {
        var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _certService.GetExpiringAsync(days)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationWithinDaysInvalid);
    }

    // ---- Garden filters ----

    [Fact]
    public async Task Garden_Filter_By_Valid_Certification_And_GrowingAreaCode()
    {
        var valid = await SeedGardenAsync("valid", "AA-1");
        var expired = await SeedGardenAsync("expired");
        var otherType = await SeedGardenAsync("other-type");
        await AddCertAsync(valid, CertificationType.VietGAP, "V", Today); // hết hạn hôm nay vẫn còn hạn
        await AddCertAsync(expired, CertificationType.VietGAP, "V", Today.AddDays(-1));
        await AddCertAsync(otherType, CertificationType.GlobalGAP, "G", Today.AddDays(40));

        var viet = await WithUnitOfWorkAsync(() => _gardenService.GetFilteredListAsync(
            new GetFarmerGardensInput { CertificationType = CertificationType.VietGAP, MaxResultCount = 100 }));
        var ids = viet.Items.Select(x => x.Id).ToList();
        ids.ShouldContain(valid);
        ids.ShouldNotContain(expired);
        ids.ShouldNotContain(otherType);

        var withCode = await WithUnitOfWorkAsync(() => _gardenService.GetFilteredListAsync(
            new GetFarmerGardensInput { HasGrowingAreaCode = true, MaxResultCount = 100 }));
        withCode.Items.Select(x => x.Id).ShouldContain(valid);
        withCode.Items.Select(x => x.Id).ShouldNotContain(expired);

        var without = await WithUnitOfWorkAsync(() => _gardenService.GetFilteredListAsync(
            new GetFarmerGardensInput { HasGrowingAreaCode = false, MaxResultCount = 100 }));
        without.Items.Select(x => x.Id).ShouldContain(expired);
        without.Items.Select(x => x.Id).ShouldNotContain(valid);
    }

    // ---- Lot ----

    [Fact]
    public async Task Lot_From_Purchase_Order_Snapshots_GrowingAreaCode()
    {
        var farmer = await SeedFarmerAsync();
        var gardenId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _gardens.InsertAsync(new FarmerGarden(gardenId, null, farmer, Guid.NewGuid(), "g")
                .WithCode("vn-snap-1"));
            await _warehouses.InsertAsync(new Warehouse(Guid.NewGuid(), null, "W-" + Guid.NewGuid().ToString("N")[..8], "Kho"));
            var order = new PurchaseOrder(orderId, null, Guid.NewGuid(), farmer, Guid.NewGuid(),
                "PO-" + orderId.ToString("N")[..10], DateTime.UtcNow) { GardenId = gardenId };
            order.Confirm();
            await _orders.InsertAsync(order);
            await _tickets.InsertAsync(new WeighingTicket(Guid.NewGuid(), null, orderId, $"T-{orderId:N}"[..30], 501m, 1m, DateTime.UtcNow));
        });

        await _orderService.CompleteAsync(orderId);

        var lot = await WithUnitOfWorkAsync(async () =>
            (await _lots.GetQueryableAsync()).Where(x => x.SourcePurchaseOrderId == orderId).First());
        lot.GrowingAreaCode.ShouldBe("VN-SNAP-1");

        // Đổi mã vườn sau đó không đổi snapshot của lô.
        await WithUnitOfWorkAsync(async () =>
        {
            var g = await _gardens.GetAsync(gardenId);
            g.SetGrowingAreaCode("VN-NEW");
            await _gardens.UpdateAsync(g);
        });
        (await WithUnitOfWorkAsync(() => _lotService.GetAsync(lot.Id))).GrowingAreaCode.ShouldBe("VN-SNAP-1");
    }

    private async Task<Guid> SeedLotAsync(Guid farmerId, Guid? gardenId, string? market = null,
        string? gac = null, string? phc = null, DateOnly? harvest = null, bool requiresLab = false)
    {
        var id = Guid.NewGuid();
        var productId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            if (requiresLab)
                await GetRequiredService<IRepository<Arily.Catalog.Product, Guid>>().InsertAsync(
                    new Arily.Catalog.Product(productId, _currentTenant.Id, Guid.NewGuid(), Guid.NewGuid(),
                        "P-" + productId.ToString("N")[..12], "Sau rieng"));
            var lot = new Lot(id, _currentTenant.Id, "L-" + id.ToString("N")[..12], Guid.NewGuid(), farmerId,
                productId, Guid.NewGuid(), 100m, DateTime.UtcNow);
            lot.SetSource(Guid.NewGuid(), gardenId);
            lot.SetOrigin(gac, phc, harvest, market);
            await _lots.InsertAsync(lot);
        });
        return id;
    }

    private async Task<string[]> WarningsAsync(Guid lotId) =>
        (await WithUnitOfWorkAsync(() => _lotService.GetAsync(lotId))).ComplianceWarnings;

    [Fact]
    public async Task Lot_ComplianceWarnings_Missing_Fields_Only_For_Export_Market()
    {
        var farmer = Guid.NewGuid();
        var domestic = await SeedLotAsync(farmer, null, "VN");
        var noMarket = await SeedLotAsync(farmer, null);
        var exportEmpty = await SeedLotAsync(farmer, null, "cn", requiresLab: true);
        var exportFull = await SeedLotAsync(farmer, null, "US", "AA-1", "PH-1", Today);
        var exportNoHarvest = await SeedLotAsync(farmer, null, "JP", "AA-1", "PH-1");

        (await WarningsAsync(domestic)).ShouldBeEmpty();
        (await WarningsAsync(noMarket)).ShouldBeEmpty();
        (await WarningsAsync(exportEmpty)).ShouldBe(new[]
        {
            LotComplianceWarnings.MissingGrowingAreaCode,
            LotComplianceWarnings.MissingPackingHouseCode,
            LotComplianceWarnings.MissingHarvestDate,
            // P3-08: lô đi CN chưa có phiếu kiểm nghiệm đạt.
            LotComplianceWarnings.MissingLabTestCadmium,
            LotComplianceWarnings.MissingLabTestAuramineO
        });
        (await WarningsAsync(exportFull)).ShouldBeEmpty();
        (await WarningsAsync(exportNoHarvest)).ShouldBe(new[] { LotComplianceWarnings.MissingHarvestDate });
    }

    [Fact]
    public async Task Lot_ComplianceWarning_GardenCertificationExpired_Rules_In_List()
    {
        var farmer = Guid.NewGuid();
        var expiredOnly = await SeedGardenAsync("a");
        var renewed = await SeedGardenAsync("b");
        var valid = await SeedGardenAsync("c");
        await AddCertAsync(expiredOnly, CertificationType.VietGAP, "1", Today.AddDays(-1));
        await AddCertAsync(renewed, CertificationType.VietGAP, "old", Today.AddDays(-10));
        await AddCertAsync(renewed, CertificationType.VietGAP, "new", Today.AddDays(90));
        await AddCertAsync(valid, CertificationType.GlobalGAP, "g", Today);

        var lotExpired = await SeedLotAsync(farmer, expiredOnly);
        var lotRenewed = await SeedLotAsync(farmer, renewed);
        var lotValid = await SeedLotAsync(farmer, valid);
        var lotNoGarden = await SeedLotAsync(farmer, null);

        var list = await WithUnitOfWorkAsync(() => _lotService.GetListAsync(
            new GetLotListInput { FarmerId = farmer, MaxResultCount = 50 }));
        var map = list.Items.ToDictionary(x => x.Id, x => x.ComplianceWarnings);

        map[lotExpired].ShouldBe(new[] { LotComplianceWarnings.GardenCertificationExpired });
        map[lotRenewed].ShouldBeEmpty();
        map[lotValid].ShouldBeEmpty();
        map[lotNoGarden].ShouldBeEmpty();
    }

    [Fact]
    public async Task Lot_UpdateOrigin_Null_Keeps_Clear_Removes_And_Validates()
    {
        var lotId = await SeedLotAsync(Guid.NewGuid(), null, "US", "AA-1", "PH-1", Today);

        var dto = await WithUnitOfWorkAsync(() => _lotService.UpdateOriginAsync(lotId,
            new UpdateLotOriginDto { PackingHouseCode = " ph-2 ", DestinationMarket = "kr" }));
        dto.GrowingAreaCode.ShouldBe("AA-1");
        dto.PackingHouseCode.ShouldBe("PH-2");
        dto.DestinationMarket.ShouldBe("KR");
        dto.HarvestDate.ShouldBe(Today);

        dto = await WithUnitOfWorkAsync(() => _lotService.UpdateOriginAsync(lotId,
            new UpdateLotOriginDto { ClearGrowingAreaCode = true, ClearHarvestDate = true }));
        dto.GrowingAreaCode.ShouldBeNull();
        dto.HarvestDate.ShouldBeNull();
        dto.ComplianceWarnings.ShouldContain(LotComplianceWarnings.MissingGrowingAreaCode);
        dto.ComplianceWarnings.ShouldContain(LotComplianceWarnings.MissingHarvestDate);

        await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _lotService.UpdateOriginAsync(lotId,
            new UpdateLotOriginDto { DestinationMarket = "USA" })));
        await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _lotService.UpdateOriginAsync(lotId,
            new UpdateLotOriginDto { PackingHouseCode = "a b" })));
        // Lỗi không làm đổi dữ liệu.
        (await WithUnitOfWorkAsync(() => _lotService.GetAsync(lotId))).DestinationMarket.ShouldBe("KR");
    }

    // ---- Tenant ----

    [Fact]
    public async Task Other_Tenant_Does_Not_See_Or_Touch_Data()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid garden, certId;
        using (_currentTenant.Change(tenantA))
        {
            garden = await SeedGardenAsync("tenant-a", "TA-1");
            certId = (await AddCertAsync(garden, CertificationType.VietGAP, "A-1", Today.AddDays(5))).Id;
        }

        using (_currentTenant.Change(tenantB))
        {
            (await WithUnitOfWorkAsync(() => _certService.GetExpiringAsync(30)))
                .Items.ShouldNotContain(x => x.CertificationId == certId);
            (await WithUnitOfWorkAsync(() => _gardenService.GetFilteredListAsync(
                new GetFarmerGardensInput { CertificationType = CertificationType.VietGAP, MaxResultCount = 100 })))
                .Items.ShouldNotContain(x => x.Id == garden);

            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _certService.GetListAsync(garden)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationGardenNotFound);
            (await Should.ThrowAsync<BusinessException>(() =>
                AddCertAsync(garden, CertificationType.Organic, "B-1", Today.AddDays(5))))
                .Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationGardenNotFound);
            (await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _certService.DeleteAsync(certId))))
                .Code.ShouldBe(ArilyDomainErrorCodes.GardenCertificationNotFound);
        }

        using (_currentTenant.Change(tenantA))
            (await WithUnitOfWorkAsync(() => _certService.GetExpiringAsync(30)))
                .Items.ShouldContain(x => x.CertificationId == certId);
    }
}

internal static class FarmerGardenTestExtensions
{
    public static FarmerGarden WithCode(this FarmerGarden g, string code)
    {
        g.SetGrowingAreaCode(code);
        return g;
    }
}
