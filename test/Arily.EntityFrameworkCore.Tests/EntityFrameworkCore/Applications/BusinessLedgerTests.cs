using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Finance.BusinessLedger;
using Arily.Sales;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

[Collection(ArilyTestConsts.CollectionDefinitionName)]
public class BusinessLedgerTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IBusinessLedgerAppService _ledger;
    private readonly IBusinessExpenseAppService _expenseService;
    private readonly IRepository<SalesOrder, Guid> _sales;
    private readonly IRepository<PurchaseOrder, Guid> _purchases;
    private readonly IRepository<BusinessExpense, Guid> _expenses;
    private readonly IRepository<Customer, Guid> _customers;
    private readonly IRepository<Farmer, Guid> _farmers;
    private readonly ICurrentTenant _currentTenant;
    private readonly IConfiguration _configuration;

    public BusinessLedgerTests()
    {
        _ledger = GetRequiredService<IBusinessLedgerAppService>();
        _expenseService = GetRequiredService<IBusinessExpenseAppService>();
        _sales = GetRequiredService<IRepository<SalesOrder, Guid>>();
        _purchases = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        _expenses = GetRequiredService<IRepository<BusinessExpense, Guid>>();
        _customers = GetRequiredService<IRepository<Customer, Guid>>();
        _farmers = GetRequiredService<IRepository<Farmer, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _configuration = GetRequiredService<IConfiguration>();
    }

    private const string ThresholdKey = "App:HouseholdBusiness:RevenueThresholdVnd";
    private const string WarnKey = "App:HouseholdBusiness:WarnRatio";

    /// <summary>Giờ VN (UTC+7) sang UTC để seed dữ liệu.</summary>
    private static DateTime Vn(int y, int m, int d, int h = 12, int min = 0) =>
        DateTime.SpecifyKind(new DateTime(y, m, d, h, min, 0), DateTimeKind.Utc) - TimeSpan.FromHours(7);

    private async Task<Guid> SeedCustomerAsync(Guid? tenantId, string name = "Khach A")
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => _customers.InsertAsync(
            new Customer(id, tenantId, "C-" + id.ToString("N")[..10], name), autoSave: true));
        return id;
    }

    private async Task<Guid> SeedFarmerAsync(Guid? tenantId, string name = "Nong dan B")
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => _farmers.InsertAsync(
            new Farmer(id, tenantId, "F-" + id.ToString("N")[..10], name, "0987654321"), autoSave: true));
        return id;
    }

    private Task SeedSaleAsync(Guid? tenantId, Guid customerId, string no, decimal total, DateTime orderDate,
        DateTime? deliveryDate, SalesOrderStatus status) =>
        WithUnitOfWorkAsync(() =>
        {
            var o = new SalesOrder(Guid.NewGuid(), tenantId, no, customerId, orderDate)
            {
                DeliveryDate = deliveryDate,
                Status = status
            };
            o.SetAmounts(total, 0m);
            return _sales.InsertAsync(o, autoSave: true);
        });

    private Task SeedPurchaseAsync(Guid? tenantId, Guid farmerId, string no, decimal gross, DateTime date, bool confirm,
        bool cancel = false) =>
        WithUnitOfWorkAsync(() =>
        {
            var p = new PurchaseOrder(Guid.NewGuid(), tenantId, Guid.NewGuid(), farmerId, Guid.NewGuid(), no, date)
            {
                GrossAmount = gross
            };
            if (confirm) p.Confirm();
            if (cancel) p.Cancel("Huy de test");
            return _purchases.InsertAsync(p, autoSave: true);
        });

    private Task SeedExpenseAsync(Guid? tenantId, DateOnly date, BusinessExpenseCategory cat, decimal amount,
        string? note = null) =>
        WithUnitOfWorkAsync(() => _expenses.InsertAsync(
            new BusinessExpense(Guid.NewGuid(), tenantId, date, cat, amount, note, null), autoSave: true));

    private static string ReadText(IRemoteStreamContent content, out byte[] bytes)
    {
        using var ms = new MemoryStream();
        content.GetStream().CopyTo(ms);
        bytes = ms.ToArray();
        return Encoding.UTF8.GetString(bytes);
    }

    private async Task WithConfigAsync(string? threshold, string? warn, Func<Task> body)
    {
        var oldT = _configuration[ThresholdKey];
        var oldW = _configuration[WarnKey];
        try
        {
            _configuration[ThresholdKey] = threshold;
            _configuration[WarnKey] = warn;
            await body();
        }
        finally
        {
            _configuration[ThresholdKey] = oldT;
            _configuration[WarnKey] = oldW;
        }
    }

    [Fact]
    public async Task Summary_Should_Total_By_Month_With_Categories_And_Profit()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var c = await SeedCustomerAsync(tenant);
            var f = await SeedFarmerAsync(tenant);
            await SeedSaleAsync(tenant, c, "S1", 1_000_000m, Vn(2026, 1, 5), Vn(2026, 1, 6), SalesOrderStatus.Delivered);
            await SeedSaleAsync(tenant, c, "S2", 2_000_000m, Vn(2026, 1, 10), Vn(2026, 1, 11), SalesOrderStatus.Completed);
            await SeedSaleAsync(tenant, c, "S3", 500_000m, Vn(2026, 2, 3), Vn(2026, 2, 4), SalesOrderStatus.Completed);
            await SeedPurchaseAsync(tenant, f, "P1", 800_000m, Vn(2026, 1, 4), confirm: true);
            await SeedExpenseAsync(tenant, new DateOnly(2026, 1, 15), BusinessExpenseCategory.Transport, 100_000m);
            await SeedExpenseAsync(tenant, new DateOnly(2026, 1, 20), BusinessExpenseCategory.Labor, 50_000m);
            await SeedExpenseAsync(tenant, new DateOnly(2026, 2, 2), BusinessExpenseCategory.Transport, 20_000m);

            var r = await WithUnitOfWorkAsync(() =>
                _ledger.GetSummaryAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 28)));

            r.Months.Count.ShouldBe(2);
            var jan = r.Months[0];
            jan.Month.ShouldBe(1);
            jan.SalesRevenue.ShouldBe(3_000_000m);
            jan.PurchaseCost.ShouldBe(800_000m);
            jan.Expenses.ShouldBe(150_000m);
            jan.ExpensesByCategory.Count.ShouldBe(2);
            jan.GrossProfit.ShouldBe(3_000_000m - 800_000m - 150_000m);
            var feb = r.Months[1];
            feb.SalesRevenue.ShouldBe(500_000m);
            feb.Expenses.ShouldBe(20_000m);
            r.Total.SalesRevenue.ShouldBe(3_500_000m);
            r.Total.PurchaseCost.ShouldBe(800_000m);
            r.Total.Expenses.ShouldBe(170_000m);
            r.Total.GrossProfit.ShouldBe(3_500_000m - 800_000m - 170_000m);
            r.Total.ExpensesByCategory.Single(x => x.Category == BusinessExpenseCategory.Transport).Amount.ShouldBe(120_000m);
            r.YearToDateRevenue.ShouldBe(3_500_000m);
        }
    }

    [Fact]
    public async Task Summary_Should_Exclude_Draft_Cancelled_Sales_And_Draft_Cancelled_Purchases()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var c = await SeedCustomerAsync(tenant);
            var f = await SeedFarmerAsync(tenant);
            await SeedSaleAsync(tenant, c, "S1", 1_000m, Vn(2026, 3, 5), Vn(2026, 3, 5), SalesOrderStatus.Delivered);
            await SeedSaleAsync(tenant, c, "S2", 9_000m, Vn(2026, 3, 5), null, SalesOrderStatus.Draft);
            await SeedSaleAsync(tenant, c, "S3", 9_000m, Vn(2026, 3, 5), null, SalesOrderStatus.Cancelled);
            await SeedPurchaseAsync(tenant, f, "P1", 400m, Vn(2026, 3, 5), confirm: true);
            await SeedPurchaseAsync(tenant, f, "P2", 7_000m, Vn(2026, 3, 5), confirm: false);
            await SeedPurchaseAsync(tenant, f, "P3", 7_000m, Vn(2026, 3, 5), confirm: true, cancel: true);

            var r = await WithUnitOfWorkAsync(() =>
                _ledger.GetSummaryAsync(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)));

            r.Total.SalesRevenue.ShouldBe(1_000m);
            r.Total.PurchaseCost.ShouldBe(400m);
        }
    }

    [Fact]
    public async Task Summary_Should_Bucket_By_Vietnam_Time_And_Fall_Back_To_OrderDate()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var c = await SeedCustomerAsync(tenant);
            // 23:30 ngày 31/1 giờ VN (16:30 UTC) thuộc tháng 1.
            await SeedSaleAsync(tenant, c, "S1", 100m, Vn(2026, 1, 20), Vn(2026, 1, 31, 23, 30), SalesOrderStatus.Delivered);
            // 00:30 ngày 1/2 giờ VN (17:30 UTC ngày 31/1) thuộc tháng 2.
            await SeedSaleAsync(tenant, c, "S2", 200m, Vn(2026, 1, 20), Vn(2026, 2, 1, 0, 30), SalesOrderStatus.Delivered);
            // Không có DeliveryDate: dùng OrderDate (tháng 2).
            await SeedSaleAsync(tenant, c, "S3", 300m, Vn(2026, 2, 10), null, SalesOrderStatus.Completed);

            var r = await WithUnitOfWorkAsync(() =>
                _ledger.GetSummaryAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 28)));

            r.Months[0].SalesRevenue.ShouldBe(100m);
            r.Months[1].SalesRevenue.ShouldBe(500m);
        }
    }

    [Fact]
    public async Task Threshold_Status_Should_Follow_Config()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var c = await SeedCustomerAsync(tenant);
            await SeedSaleAsync(tenant, c, "S1", 850m, Vn(2026, 4, 5), Vn(2026, 4, 5), SalesOrderStatus.Delivered);
            var range = (new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));

            await WithConfigAsync("2000", "0.8", async () =>
            {
                var r = await WithUnitOfWorkAsync(() => _ledger.GetSummaryAsync(range.Item1, range.Item2));
                r.ThresholdStatus.ShouldBe(HouseholdRevenueThresholdStatus.Below);
                r.ThresholdVnd.ShouldBe(2000m);
            });
            await WithConfigAsync("1000", "0.8", async () =>
            {
                var r = await WithUnitOfWorkAsync(() => _ledger.GetSummaryAsync(range.Item1, range.Item2));
                r.ThresholdStatus.ShouldBe(HouseholdRevenueThresholdStatus.Approaching);
                r.RevenueRatio.ShouldBe(0.85m);
            });
            // Doanh thu đúng bằng ngưỡng: chưa vượt, là Approaching.
            await WithConfigAsync("850", "0.8", async () =>
            {
                var r = await WithUnitOfWorkAsync(() => _ledger.GetSummaryAsync(range.Item1, range.Item2));
                r.ThresholdStatus.ShouldBe(HouseholdRevenueThresholdStatus.Approaching);
                r.RevenueRatio.ShouldBe(1m);
            });
            // Vượt ngưỡng 1 đồng: Exceeded.
            await WithConfigAsync("849", "0.8", async () =>
            {
                var r = await WithUnitOfWorkAsync(() => _ledger.GetSummaryAsync(range.Item1, range.Item2));
                r.ThresholdStatus.ShouldBe(HouseholdRevenueThresholdStatus.Exceeded);
            });
            await WithConfigAsync("0", null, async () =>
            {
                var r = await WithUnitOfWorkAsync(() => _ledger.GetSummaryAsync(range.Item1, range.Item2));
                r.ThresholdStatus.ShouldBe(HouseholdRevenueThresholdStatus.NotConfigured);
            });
        }
    }

    [Fact]
    public void Default_Threshold_Should_Be_One_Billion()
    {
        BusinessLedgerAppService.DefaultThresholdVnd.ShouldBe(1_000_000_000m);
    }

    [Theory]
    [InlineData(800_000_000, HouseholdRevenueThresholdStatus.Approaching)] // 80% ngưỡng 1 tỷ
    [InlineData(1_000_000_000, HouseholdRevenueThresholdStatus.Approaching)] // đúng 1 tỷ: chưa vượt
    [InlineData(1_000_000_001, HouseholdRevenueThresholdStatus.Exceeded)]
    public async Task Default_Threshold_Boundary_Should_Use_One_Billion(long revenue, HouseholdRevenueThresholdStatus expected)
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var c = await SeedCustomerAsync(tenant);
            await SeedSaleAsync(tenant, c, "S-BIG", revenue, Vn(2026, 4, 5), Vn(2026, 4, 5), SalesOrderStatus.Delivered);

            // Không cấu hình ngưỡng: dùng mặc định 1 tỷ, ngưỡng cảnh báo mặc định 80%.
            await WithConfigAsync(null, null, async () =>
            {
                var r = await WithUnitOfWorkAsync(() =>
                    _ledger.GetSummaryAsync(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)));
                r.ThresholdVnd.ShouldBe(1_000_000_000m);
                r.ThresholdStatus.ShouldBe(expected);
            });
        }
    }

    [Fact]
    public async Task Invalid_Range_Should_Throw()
    {
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ledger.GetSummaryAsync(new DateOnly(2026, 5, 2), new DateOnly(2026, 5, 1)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.BusinessLedgerRangeInvalid);

        // 367 ngày
        ex = await Should.ThrowAsync<BusinessException>(() =>
            _ledger.GetSummaryAsync(new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 2)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.BusinessLedgerRangeInvalid);

        ex = await Should.ThrowAsync<BusinessException>(() =>
            _ledger.ExportCsvAsync(new DateOnly(2026, 5, 2), new DateOnly(2026, 5, 1)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.BusinessLedgerRangeInvalid);
    }

    [Fact]
    public async Task Export_Should_Have_Bom_Be_Injection_Safe_And_Omit_Phone()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var c = await SeedCustomerAsync(tenant, "=1+1");
            var f = await SeedFarmerAsync(tenant, "Nong dan B");
            await SeedSaleAsync(tenant, c, "S-CSV", 1_000m, Vn(2026, 6, 5), Vn(2026, 6, 5), SalesOrderStatus.Delivered);
            await SeedPurchaseAsync(tenant, f, "P-CSV", 400m, Vn(2026, 6, 6), confirm: true);
            await SeedExpenseAsync(tenant, new DateOnly(2026, 6, 7), BusinessExpenseCategory.Rent, 300m, "+cmd");

            var content = await WithUnitOfWorkAsync(() =>
                _ledger.ExportCsvAsync(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));
            var text = ReadText(content, out var bytes);

            bytes.Take(3).ToArray().ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
            text.ShouldContain("Ngày");
            text.ShouldContain("S-CSV");
            text.ShouldContain("P-CSV");
            text.ShouldContain(",'=1+1,");
            text.ShouldNotContain(",=1+1");
            // Nội dung chi phí luôn mở đầu bằng tên loại ("Rent: +cmd") nên ô không bắt đầu bằng ký tự công thức.
            text.ShouldContain(",Rent: +cmd,");
            text.ShouldNotContain("0987654321");
            // tiêu đề + 3 dòng chứng từ
            text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(4);
        }
    }

    [Fact]
    public async Task Export_Over_Limit_Should_Throw_Instead_Of_Truncating()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var date = new DateOnly(2026, 7, 1);
            var items = Enumerable.Range(0, BusinessLedgerAppService.MaxExportRows + 1)
                .Select(_ => new BusinessExpense(Guid.NewGuid(), tenant, date, BusinessExpenseCategory.Other, 1m, null, null))
                .ToList();
            await WithUnitOfWorkAsync(() => _expenses.InsertManyAsync(items, autoSave: true));

            var ex = await Should.ThrowAsync<BusinessException>(() =>
                _ledger.ExportCsvAsync(date, date));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.BusinessLedgerTooManyRows);
        }
    }

    [Fact]
    public async Task Other_Tenant_Should_See_No_Data()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        using (_currentTenant.Change(tenantA))
        {
            var c = await SeedCustomerAsync(tenantA);
            await SeedSaleAsync(tenantA, c, "S-A", 1_000m, Vn(2026, 8, 5), Vn(2026, 8, 5), SalesOrderStatus.Delivered);
            await SeedExpenseAsync(tenantA, new DateOnly(2026, 8, 6), BusinessExpenseCategory.Fee, 10m);
        }

        using (_currentTenant.Change(tenantB))
        {
            var r = await WithUnitOfWorkAsync(() =>
                _ledger.GetSummaryAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31)));
            r.Total.SalesRevenue.ShouldBe(0m);
            r.Total.Expenses.ShouldBe(0m);
            r.YearToDateRevenue.ShouldBe(0m);

            var list = await WithUnitOfWorkAsync(() => _expenseService.GetListAsync(new GetBusinessExpensesInput()));
            list.TotalCount.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Expense_Crud_Should_Validate_And_Filter()
    {
        var tenant = Guid.NewGuid();
        using (_currentTenant.Change(tenant))
        {
            var created = await WithUnitOfWorkAsync(() => _expenseService.CreateAsync(new CreateUpdateBusinessExpenseDto
            {
                ExpenseDate = new DateOnly(2026, 9, 1),
                Category = BusinessExpenseCategory.Packaging,
                Amount = 5_000m
            }));
            await WithUnitOfWorkAsync(() => _expenseService.CreateAsync(new CreateUpdateBusinessExpenseDto
            {
                ExpenseDate = new DateOnly(2026, 9, 20),
                Category = BusinessExpenseCategory.Rent,
                Amount = 6_000m
            }));

            var ex = await Should.ThrowAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(() => _expenseService.CreateAsync(new CreateUpdateBusinessExpenseDto
                {
                    ExpenseDate = new DateOnly(2026, 9, 1),
                    Category = BusinessExpenseCategory.Other,
                    Amount = 0m
                })));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.BusinessExpenseAmountInvalid);

            var byCat = await WithUnitOfWorkAsync(() => _expenseService.GetListAsync(
                new GetBusinessExpensesInput { Category = BusinessExpenseCategory.Rent }));
            byCat.TotalCount.ShouldBe(1);

            var byDate = await WithUnitOfWorkAsync(() => _expenseService.GetListAsync(
                new GetBusinessExpensesInput { From = new DateOnly(2026, 9, 1), To = new DateOnly(2026, 9, 10) }));
            byDate.TotalCount.ShouldBe(1);

            await WithUnitOfWorkAsync(() => _expenseService.DeleteAsync(created.Id));
            var missing = await Should.ThrowAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(() => _expenseService.GetAsync(created.Id)));
            missing.Code.ShouldBe(ArilyDomainErrorCodes.BusinessExpenseNotFound);
        }
    }
}
