using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Arily.Enums;

namespace Arily.Finance.BusinessLedger;

/// <summary>Trạng thái doanh thu luỹ kế trong năm so với ngưỡng kê khai thuế của hộ kinh doanh.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HouseholdRevenueThresholdStatus
{
    NotConfigured = 0,
    Below = 1,
    Approaching = 2,
    Exceeded = 3
}

public class BusinessLedgerExpenseByCategoryDto
{
    public BusinessExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>Số liệu một kỳ (cũng dùng làm tổng cả kỳ).</summary>
public class BusinessLedgerPeriodDto
{
    /// <summary>Tổng NetAmount (đã gồm VAT) của đơn bán Delivered/Completed.</summary>
    public decimal SalesRevenue { get; set; }
    public decimal SalesVat { get; set; }
    public decimal PurchaseCost { get; set; }
    public decimal Expenses { get; set; }
    public List<BusinessLedgerExpenseByCategoryDto> ExpensesByCategory { get; set; } = new();
    public decimal GrossProfit { get; set; }
}

public class BusinessLedgerMonthDto : BusinessLedgerPeriodDto
{
    public int Year { get; set; }
    public int Month { get; set; }
}

public class BusinessLedgerSummaryDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public List<BusinessLedgerMonthDto> Months { get; set; } = new();
    public BusinessLedgerPeriodDto Total { get; set; } = new();

    /// <summary>Doanh thu luỹ kế từ 1/1 năm của <see cref="To"/> đến hết <see cref="To"/>, theo giờ VN.</summary>
    public decimal YearToDateRevenue { get; set; }

    public HouseholdRevenueThresholdStatus ThresholdStatus { get; set; }
    public decimal ThresholdVnd { get; set; }

    /// <summary>YearToDateRevenue / ThresholdVnd; 0 khi chưa cấu hình ngưỡng.</summary>
    public decimal RevenueRatio { get; set; }
}
