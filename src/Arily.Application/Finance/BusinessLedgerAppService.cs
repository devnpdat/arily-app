using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance.BusinessLedger;
using Arily.Sales;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

[RemoteService(IsEnabled = false)]
public class BusinessLedgerAppService : ArilyAppService, IBusinessLedgerAppService
{
    public const int MaxRangeDays = 366;
    public const int MaxExportRows = 10000;

    public const string ThresholdConfigKey = "App:HouseholdBusiness:RevenueThresholdVnd";
    public const string WarnRatioConfigKey = "App:HouseholdBusiness:WarnRatio";
    // Căn cứ: NĐ 141/2026/NĐ-CP (29/4/2026) sửa NĐ 68/2026/NĐ-CP: hộ kinh doanh doanh thu năm từ 1 tỷ đồng
    // trở xuống không chịu GTGT/TNCN; trên 1 tỷ phải dùng hoá đơn điện tử. So sánh "Exceeded" là `>` ngưỡng.
    public const decimal DefaultThresholdVnd = 1_000_000_000m;
    public const decimal DefaultWarnRatio = 0.8m;

    private readonly IRepository<SalesOrder, Guid> _salesRepository;
    private readonly IRepository<PurchaseOrder, Guid> _purchaseRepository;
    private readonly IRepository<BusinessExpense, Guid> _expenseRepository;
    private readonly IRepository<Customer, Guid> _customerRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IConfiguration _configuration;

    public BusinessLedgerAppService(
        IRepository<SalesOrder, Guid> salesRepository,
        IRepository<PurchaseOrder, Guid> purchaseRepository,
        IRepository<BusinessExpense, Guid> expenseRepository,
        IRepository<Customer, Guid> customerRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IConfiguration configuration)
    {
        _salesRepository = salesRepository;
        _purchaseRepository = purchaseRepository;
        _expenseRepository = expenseRepository;
        _customerRepository = customerRepository;
        _farmerRepository = farmerRepository;
        _configuration = configuration;
    }

    // Doanh thu: đơn bán đã giao (Delivered) hoặc hoàn tất (Completed).
    // Ngày ghi nhận = DeliveryDate (lúc hàng giao, phát sinh doanh thu); nếu chưa có DeliveryDate thì dùng OrderDate.
    private async Task<IQueryable<SalesOrder>> RevenueSalesAsync()
        => (await _salesRepository.GetQueryableAsync())
            .Where(o => o.Status == SalesOrderStatus.Delivered || o.Status == SalesOrderStatus.Completed);

    // Giá vốn: bỏ Draft và Cancelled; chỉ tính phiếu đã mua thật (Confirmed, Completed).
    private async Task<IQueryable<PurchaseOrder>> CostPurchasesAsync()
        => (await _purchaseRepository.GetQueryableAsync())
            .Where(p => p.Status == PurchaseOrderStatus.Confirmed || p.Status == PurchaseOrderStatus.Completed);

    public async Task<BusinessLedgerSummaryDto> GetSummaryAsync(DateOnly? from, DateOnly? to)
    {
        var (fromDate, toDate) = ResolveRange(from, to);
        var (startUtc, endUtc) = ToUtcRange(fromDate, toDate);

        // Sổ theo tháng: gộp GroupBy ở DB, tháng tính theo giờ VN (UTC + 7h).
        var sales = (await RevenueSalesAsync())
            .Where(o => (o.DeliveryDate ?? o.OrderDate) >= startUtc && (o.DeliveryDate ?? o.OrderDate) < endUtc)
            .GroupBy(o => new
            {
                Y = (o.DeliveryDate ?? o.OrderDate).AddHours(7).Year,
                M = (o.DeliveryDate ?? o.OrderDate).AddHours(7).Month
            })
            .Select(g => new { g.Key.Y, g.Key.M, Revenue = g.Sum(x => x.NetAmount), Vat = g.Sum(x => x.VatAmount) });
        var salesRows = await AsyncExecuter.ToListAsync(sales);

        var purchases = (await CostPurchasesAsync())
            .Where(p => p.PurchaseDate >= startUtc && p.PurchaseDate < endUtc)
            .GroupBy(p => new { Y = p.PurchaseDate.AddHours(7).Year, M = p.PurchaseDate.AddHours(7).Month })
            .Select(g => new { g.Key.Y, g.Key.M, Cost = g.Sum(x => x.GrossAmount) });
        var purchaseRows = await AsyncExecuter.ToListAsync(purchases);

        var expenses = (await _expenseRepository.GetQueryableAsync())
            .Where(e => e.ExpenseDate >= fromDate && e.ExpenseDate <= toDate)
            .GroupBy(e => new { e.ExpenseDate.Year, e.ExpenseDate.Month, e.Category })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Category, Amount = g.Sum(x => x.Amount) });
        var expenseRows = await AsyncExecuter.ToListAsync(expenses);

        var result = new BusinessLedgerSummaryDto { From = fromDate, To = toDate };
        var cursor = new DateOnly(fromDate.Year, fromDate.Month, 1);
        var last = new DateOnly(toDate.Year, toDate.Month, 1);
        while (cursor <= last)
        {
            var y = cursor.Year;
            var m = cursor.Month;
            var month = new BusinessLedgerMonthDto { Year = y, Month = m };
            month.SalesRevenue = salesRows.Where(r => r.Y == y && r.M == m).Sum(r => r.Revenue);
            month.SalesVat = salesRows.Where(r => r.Y == y && r.M == m).Sum(r => r.Vat);
            month.PurchaseCost = purchaseRows.Where(r => r.Y == y && r.M == m).Sum(r => r.Cost);
            month.ExpensesByCategory = expenseRows.Where(r => r.Year == y && r.Month == m)
                .Select(r => new BusinessLedgerExpenseByCategoryDto { Category = r.Category, Amount = r.Amount })
                .OrderBy(r => r.Category).ToList();
            month.Expenses = month.ExpensesByCategory.Sum(r => r.Amount);
            month.GrossProfit = month.SalesRevenue - month.PurchaseCost - month.Expenses;
            result.Months.Add(month);
            cursor = cursor.AddMonths(1);
        }

        result.Total.SalesRevenue = result.Months.Sum(m => m.SalesRevenue);
        result.Total.SalesVat = result.Months.Sum(m => m.SalesVat);
        result.Total.PurchaseCost = result.Months.Sum(m => m.PurchaseCost);
        result.Total.ExpensesByCategory = result.Months.SelectMany(m => m.ExpensesByCategory)
            .GroupBy(e => e.Category)
            .Select(g => new BusinessLedgerExpenseByCategoryDto { Category = g.Key, Amount = g.Sum(x => x.Amount) })
            .OrderBy(e => e.Category).ToList();
        result.Total.Expenses = result.Total.ExpensesByCategory.Sum(e => e.Amount);
        result.Total.GrossProfit = result.Total.SalesRevenue - result.Total.PurchaseCost - result.Total.Expenses;

        // Luỹ kế năm: từ 1/1 năm của "to" (giờ VN) đến hết ngày "to".
        var ytdStart = new DateOnly(toDate.Year, 1, 1);
        var (ytdStartUtc, ytdEndUtc) = ToUtcRange(ytdStart, toDate);
        var ytdQuery = (await RevenueSalesAsync())
            .Where(o => (o.DeliveryDate ?? o.OrderDate) >= ytdStartUtc && (o.DeliveryDate ?? o.OrderDate) < ytdEndUtc)
            .Select(o => (decimal?)o.NetAmount);
        result.YearToDateRevenue = await AsyncExecuter.SumAsync(ytdQuery) ?? 0m;

        // Ngưỡng doanh thu hộ kinh doanh phải đối chiếu văn bản pháp luật hiện hành; cấu hình theo môi trường
        var threshold = ReadThreshold();
        var warnRatio = ReadWarnRatio();
        result.ThresholdVnd = threshold;
        if (threshold <= 0)
        {
            result.ThresholdStatus = HouseholdRevenueThresholdStatus.NotConfigured;
            result.RevenueRatio = 0m;
        }
        else
        {
            result.RevenueRatio = Math.Round(result.YearToDateRevenue / threshold, 4);
            var exact = result.YearToDateRevenue / threshold;
            // Doanh thu đúng bằng ngưỡng vẫn là "từ ngưỡng trở xuống": chưa Exceeded, mà là Approaching.
            result.ThresholdStatus = result.YearToDateRevenue > threshold ? HouseholdRevenueThresholdStatus.Exceeded
                : exact >= warnRatio ? HouseholdRevenueThresholdStatus.Approaching
                : HouseholdRevenueThresholdStatus.Below;
        }

        return result;
    }

    public async Task<IRemoteStreamContent> ExportCsvAsync(DateOnly? from, DateOnly? to)
    {
        await EnsureCanExportAsync();
        var (fromDate, toDate) = ResolveRange(from, to);
        var (startUtc, endUtc) = ToUtcRange(fromDate, toDate);

        var salesQuery = (await RevenueSalesAsync())
            .Where(o => (o.DeliveryDate ?? o.OrderDate) >= startUtc && (o.DeliveryDate ?? o.OrderDate) < endUtc);
        var purchaseQuery = (await CostPurchasesAsync())
            .Where(p => p.PurchaseDate >= startUtc && p.PurchaseDate < endUtc);
        var expenseQuery = (await _expenseRepository.GetQueryableAsync())
            .Where(e => e.ExpenseDate >= fromDate && e.ExpenseDate <= toDate);

        // Đếm trước: vượt giới hạn thì báo lỗi, không cắt ngầm.
        var total = (long)await AsyncExecuter.CountAsync(salesQuery)
                    + await AsyncExecuter.CountAsync(purchaseQuery)
                    + await AsyncExecuter.CountAsync(expenseQuery);
        if (total > MaxExportRows)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessLedgerTooManyRows);

        // Chỉ lấy tên khách/nông dân, không lấy SĐT hay địa chỉ.
        var customers = await _customerRepository.GetQueryableAsync();
        var salesRows = await AsyncExecuter.ToListAsync(
            from o in salesQuery
            join c in customers on o.CustomerId equals c.Id
            select new { o.OrderNo, o.OrderDate, o.DeliveryDate, o.NetAmount, o.VatAmount, c.FullName });

        var farmers = await _farmerRepository.GetQueryableAsync();
        var purchaseRows = await AsyncExecuter.ToListAsync(
            from p in purchaseQuery
            join f in farmers on p.FarmerId equals f.Id
            select new { p.OrderNo, p.PurchaseDate, p.GrossAmount, f.FullName });

        var expenseRows = await AsyncExecuter.ToListAsync(expenseQuery.Select(e => new
        {
            e.ExpenseDate, e.Category, e.Amount, e.Note, e.ReferenceNo, e.Id
        }));

        var lines = new List<(DateOnly Date, int Order, string Type, string No, string Content, decimal Revenue, decimal Vat, decimal Cost)>();
        foreach (var r in salesRows)
            lines.Add((VietnamDate.Today(r.DeliveryDate ?? r.OrderDate), 0, "Bán", r.OrderNo, r.FullName, r.NetAmount, r.VatAmount, 0m));
        foreach (var r in purchaseRows)
            lines.Add((VietnamDate.Today(r.PurchaseDate), 1, "Mua", r.OrderNo, r.FullName, 0m, 0m, r.GrossAmount));
        foreach (var r in expenseRows)
        {
            var content = string.IsNullOrWhiteSpace(r.Note) ? r.Category.ToString() : $"{r.Category}: {r.Note}";
            lines.Add((r.ExpenseDate, 2, "Chi phí", r.ReferenceNo ?? string.Empty, content, 0m, 0m, r.Amount));
        }

        var sb = new StringBuilder();
        sb.Append(string.Join(",", "Ngày", "Loại", "Số chứng từ", "Nội dung", "Doanh thu", "Thuế GTGT", "Chi phí")).Append("\r\n");
        foreach (var l in lines.OrderBy(x => x.Date).ThenBy(x => x.Order).ThenBy(x => x.No, StringComparer.Ordinal))
        {
            sb.Append(string.Join(",",
                CsvSafe.Cell(l.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                CsvSafe.Cell(l.Type),
                CsvSafe.Cell(l.No),
                CsvSafe.Cell(l.Content),
                CsvSafe.Cell(l.Revenue.ToString("0", CultureInfo.InvariantCulture)),
                CsvSafe.Cell(l.Vat.ToString("0", CultureInfo.InvariantCulture)),
                CsvSafe.Cell(l.Cost.ToString("0", CultureInfo.InvariantCulture)))).Append("\r\n");
        }

        var fileName = $"so-doanh-thu-{fromDate:yyyyMMdd}-{toDate:yyyyMMdd}.csv";
        return CsvSafe.ToFile(sb, fileName);
    }

    /// <summary>Mặc định: từ 1/1 năm của "to" đến hôm nay (giờ VN). Sai khi to &lt; from hoặc dài hơn 366 ngày.</summary>
    private (DateOnly From, DateOnly To) ResolveRange(DateOnly? from, DateOnly? to)
    {
        var toDate = to ?? VietnamDate.Today(Clock.Now);
        var fromDate = from ?? new DateOnly(toDate.Year, 1, 1);
        if (fromDate > toDate || toDate.DayNumber - fromDate.DayNumber + 1 > MaxRangeDays)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessLedgerRangeInvalid);
        return (fromDate, toDate);
    }

    /// <summary>[00:00 ngày from giờ VN, 00:00 ngày to+1 giờ VN) đổi sang UTC.</summary>
    private static (DateTime StartUtc, DateTime EndUtc) ToUtcRange(DateOnly from, DateOnly to)
    {
        var start = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) - VietnamDate.Offset;
        var end = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) - VietnamDate.Offset;
        return (start, end);
    }

    private decimal ReadThreshold()
    {
        var raw = _configuration[ThresholdConfigKey];
        if (string.IsNullOrWhiteSpace(raw)) return DefaultThresholdVnd;
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }

    private decimal ReadWarnRatio()
    {
        var raw = _configuration[WarnRatioConfigKey];
        if (string.IsNullOrWhiteSpace(raw)) return DefaultWarnRatio;
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v > 0m && v <= 1m
            ? v
            : DefaultWarnRatio;
    }
}
