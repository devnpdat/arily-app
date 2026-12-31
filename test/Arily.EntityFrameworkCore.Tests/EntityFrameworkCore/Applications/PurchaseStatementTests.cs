using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Finance.PurchaseStatements;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class PurchaseStatementTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseStatementAppService _service;
    private readonly IRepository<PurchaseOrder, Guid> _purchases;
    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly ICurrentTenant _currentTenant;

    public PurchaseStatementTests()
    {
        _service = GetRequiredService<IPurchaseStatementAppService>();
        _purchases = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    /// <summary>Giờ VN (UTC+7) sang UTC để seed dữ liệu.</summary>
    private static DateTime Vn(int y, int m, int d, int h = 12, int min = 0) =>
        DateTime.SpecifyKind(new DateTime(y, m, d, h, min, 0), DateTimeKind.Utc) - TimeSpan.FromHours(7);

    private async Task<Guid> SeedFarmerAsync(Guid tenantId, string name, string? address = "Xa A, Huyen B")
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => _farmers.InsertAsync(
            new Farmer(id, tenantId, "F-" + id.ToString("N")[..10], name, "0987654321") { Address = address },
            autoSave: true));
        return id;
    }

    private async Task<Guid> SeedOrderAsync(Guid tenantId, Guid farmerId, string no, DateTime date,
        decimal qty = 100m, decimal price = 10_000m, string state = "confirm")
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(() =>
        {
            var p = new PurchaseOrder(id, tenantId, Guid.NewGuid(), farmerId, Guid.NewGuid(), no, date)
            {
                ExpectedQuantityKg = qty,
                UnitPrice = price,
                GrossAmount = qty * price
            };
            if (state is "confirm" or "complete" or "cancel") p.Confirm();
            if (state == "complete") p.Complete();
            if (state == "cancel") p.Cancel("Huy de test");
            return _purchases.InsertAsync(p, autoSave: true);
        });
        return id;
    }

    private static string ReadText(IRemoteStreamContent content, out byte[] bytes)
    {
        using var ms = new MemoryStream();
        content.GetStream().CopyTo(ms);
        bytes = ms.ToArray();
        return Encoding.UTF8.GetString(bytes);
    }

    private static CreatePurchaseStatementDto Period(DateOnly from, DateOnly to) =>
        new() { PeriodFrom = from, PeriodTo = to };

    [Fact]
    public async Task Create_Should_Use_Vietnam_Time_For_Period()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "Nguyen Van A");
            var inMonth = await SeedOrderAsync(tenant, f, "O1", Vn(2026, 1, 31, 23, 30)); // 16:30 UTC ngày 31
            await SeedOrderAsync(tenant, f, "O2", Vn(2026, 2, 1, 0, 30));                  // sang tháng 2 theo giờ VN
            await SeedOrderAsync(tenant, f, "O3", Vn(2025, 12, 31, 23, 59));

            var dto = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31))));

            dto.Lines.Count.ShouldBe(1);
            dto.Lines[0].PurchaseOrderId.ShouldBe(inMonth);
            dto.Lines[0].PurchaseDate.ShouldBe(new DateOnly(2026, 1, 31));
            dto.Lines[0].SellerName.ShouldBe("Nguyen Van A");
            dto.Lines[0].SellerAddress.ShouldBe("Xa A, Huyen B");
            dto.TotalAmount.ShouldBe(1_000_000m);
            dto.Status.ShouldBe(PurchaseStatementStatus.Draft);
        }
    }

    [Fact]
    public async Task Create_Should_Exclude_Draft_And_Cancelled_Orders()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "B");
            await SeedOrderAsync(tenant, f, "D1", Vn(2026, 3, 5), state: "draft");
            await SeedOrderAsync(tenant, f, "X1", Vn(2026, 3, 6), state: "cancel");
            var ok1 = await SeedOrderAsync(tenant, f, "C1", Vn(2026, 3, 7), state: "confirm");
            var ok2 = await SeedOrderAsync(tenant, f, "C2", Vn(2026, 3, 8), state: "complete");

            var dto = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31))));

            dto.Lines.Select(x => x.PurchaseOrderId).ShouldBe(new[] { ok1, ok2 }, ignoreOrder: true);
        }
    }

    [Fact]
    public async Task Create_Should_Fail_When_No_Orders()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)))));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementNoOrders);
        }
    }

    [Fact]
    public async Task Orders_In_Locked_Statement_Should_Not_Enter_New_Statement()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "C");
            var o1 = await SeedOrderAsync(tenant, f, "L1", Vn(2026, 5, 10));
            var first = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31))));
            await WithUnitOfWorkAsync(() => _service.LockAsync(first.Id));

            var o2 = await SeedOrderAsync(tenant, f, "L2", Vn(2026, 5, 20));
            var second = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31))));

            second.Lines.Select(x => x.PurchaseOrderId).ShouldBe(new[] { o2 });
            second.Lines.ShouldNotContain(x => x.PurchaseOrderId == o1);
        }
    }

    [Fact]
    public async Task Draft_Orders_Can_Be_In_Two_Drafts_But_Only_One_Can_Lock()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "D");
            await SeedOrderAsync(tenant, f, "T1", Vn(2026, 6, 10));
            var a = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30))));
            var b = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30))));

            await WithUnitOfWorkAsync(() => _service.LockAsync(a.Id));
            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _service.LockAsync(b.Id)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementOrderAlreadyLocked);
        }
    }

    [Fact]
    public async Task Locked_Statement_Cannot_Be_Regenerated_Or_Deleted()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "E");
            await SeedOrderAsync(tenant, f, "K1", Vn(2026, 7, 10));
            var s = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31))));
            var locked = await WithUnitOfWorkAsync(() => _service.LockAsync(s.Id));
            locked.Status.ShouldBe(PurchaseStatementStatus.Locked);
            locked.LockedAt.ShouldNotBeNull();

            var e1 = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() =>
                _service.RegenerateAsync(s.Id, Period(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)))));
            e1.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementLocked);

            var e2 = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _service.DeleteAsync(s.Id)));
            e2.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementLocked);

            var e3 = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _service.LockAsync(s.Id)));
            e3.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementLocked);

            (await WithUnitOfWorkAsync(() => _service.GetAsync(s.Id))).Lines.Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Draft_Can_Be_Regenerated_And_Deleted()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "G");
            await SeedOrderAsync(tenant, f, "R1", Vn(2026, 8, 10));
            var s = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31))));
            await SeedOrderAsync(tenant, f, "R2", Vn(2026, 8, 12), qty: 50m, price: 20_000m);

            var again = await WithUnitOfWorkAsync(() =>
                _service.RegenerateAsync(s.Id, Period(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31))));
            again.Lines.Count.ShouldBe(2);
            again.TotalAmount.ShouldBe(2_000_000m);

            await WithUnitOfWorkAsync(() => _service.DeleteAsync(s.Id));
            var ex = await Should.ThrowAsync<BusinessException>(() => WithUnitOfWorkAsync(() => _service.GetAsync(s.Id)));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementNotFound);
        }
    }

    [Fact]
    public async Task Numbers_Should_Increase_Per_Year()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "H");
            await SeedOrderAsync(tenant, f, "N1", Vn(2026, 9, 10));
            var a = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30))));
            var b = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30))));

            a.No.ShouldMatch(@"^BK-\d{4}-\d{4}$");
            var na = int.Parse(a.No[^4..]);
            var nb = int.Parse(b.No[^4..]);
            nb.ShouldBe(na + 1);
            b.No[..8].ShouldBe(a.No[..8]);
        }
    }

    [Fact]
    public async Task NextNo_Should_Pass_9999_Without_Duplicates()
    {
        var tenant = Guid.NewGuid();
        var manager = GetRequiredService<PurchaseStatementManager>();
        var repo = GetRequiredService<IRepository<PurchaseStatement, Guid>>();
        var year = VietnamDate.Today(GetRequiredService<Volo.Abp.Timing.IClock>().Now).Year;
        var prefix = $"BK-{year}-";

        Task Seed(string no) => WithUnitOfWorkAsync(() => repo.InsertAsync(
            new PurchaseStatement(Guid.NewGuid(), tenant, no, new DateOnly(year, 1, 1), new DateOnly(year, 1, 31), null, null, null),
            autoSave: true));

        using (_currentTenant.Change(tenant))
        {
            await Seed(prefix + "9998");
            await Seed(prefix + "9999");
            (await WithUnitOfWorkAsync(() => manager.NextNoAsync())).ShouldBe(prefix + "10000");

            await Seed(prefix + "10000");
            (await WithUnitOfWorkAsync(() => manager.NextNoAsync())).ShouldBe(prefix + "10001");
        }
    }

    [Fact]
    public async Task Export_Csv_Should_Have_Bom_Note_Blank_Cccd_And_Neutralise_Formulas()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "=HYPERLINK(\"http://x\")", address: "+cmd, ghi chu");
            await SeedOrderAsync(tenant, f, "E1", Vn(2026, 10, 10));
            var s = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31))));

            var content = await WithUnitOfWorkAsync(() => _service.ExportCsvAsync(s.Id));
            var text = ReadText(content, out var bytes);

            bytes.Take(3).ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
            text.ShouldContain(PurchaseStatementExporter.DraftNote);
            text.ShouldContain("Mẫu số 02/TNDN (Thông tư 20/2026/TT-BTC)");
            text.ShouldNotContain("01/TNDN");
            text.ShouldContain("Số định danh cá nhân (ghi tay)");
            text.ShouldContain("NĐ 320/2025/NĐ-CP");
            text.ShouldContain("'=HYPERLINK");
            text.ShouldContain("\"'+cmd, ghi chu\"");
            text.ShouldNotContain(",=HYPERLINK");
            content.ContentType.ShouldBe("text/csv");
        }
    }

    [Fact]
    public async Task Export_Html_Should_Encode_Data_And_Show_Note_And_Words()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var f = await SeedFarmerAsync(tenant, "<script>alert(1)</script>");
            await SeedOrderAsync(tenant, f, "H1", Vn(2026, 11, 10), qty: 125m, price: 10_000m);
            var s = await WithUnitOfWorkAsync(() =>
                _service.CreateAsync(Period(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30))));

            var content = await WithUnitOfWorkAsync(() => _service.ExportHtmlAsync(
                s.Id, new PurchaseStatementBuyerInfo { Name = "<b>Cty</b>" }));
            var html = ReadText(content, out _);

            html.ShouldNotContain("<script>");
            html.ShouldNotContain("<b>Cty</b>");
            html.ShouldContain("&lt;script&gt;");
            html.ShouldContain("BẢNG KÊ THU MUA HÀNG HOÁ, DỊCH VỤ MUA VÀO KHÔNG CÓ HOÁ ĐƠN");
            html.ShouldContain(PurchaseStatementExporter.DraftNote);
            html.ShouldContain("Mẫu số 02/TNDN");
            html.ShouldNotContain("01/TNDN");
            html.ShouldContain("Số định danh cá nhân (ghi tay)");
            html.ShouldContain("NĐ 320/2025/NĐ-CP");
            html.ShouldContain("Một triệu hai trăm năm mươi nghìn đồng");
            html.ShouldContain("1.250.000");
            content.ContentType.ShouldBe("text/html");
        }
    }

    [Theory]
    [InlineData("0", "Không đồng")]
    [InlineData("1000005", "Một triệu không trăm linh năm đồng")]
    [InlineData("1250000", "Một triệu hai trăm năm mươi nghìn đồng")]
    [InlineData("21000000000", "Hai mươi mốt tỷ đồng")]
    public void Amount_In_Words(string amount, string expected)
    {
        VndAmountInWords.Read(decimal.Parse(amount)).ShouldBe(expected);
    }

    [Fact]
    public void Domain_Should_Reject_Edits_When_Locked_And_Bad_Range()
    {
        var s = new PurchaseStatement(Guid.NewGuid(), null, "BK-2026-0001",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), null, null, null);
        s.SetTotal(10m);
        s.Lock(DateTime.UtcNow);

        Should.Throw<BusinessException>(() => s.UpdateHeader(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), null))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementLocked);
        Should.Throw<BusinessException>(() => s.SetTotal(5m))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementLocked);

        Should.Throw<BusinessException>(() => PurchaseStatement.ValidateRange(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementRangeInvalid);
        Should.Throw<BusinessException>(() => PurchaseStatement.ValidateRange(new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 2)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseStatementRangeInvalid);
    }
}
