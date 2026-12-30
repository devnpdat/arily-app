using System;
using System.Collections.Generic;
using Arily.Enums;

namespace Arily.FarmerLinks;

/// <summary>P3-07: một dòng theo tháng (giờ VN) của bản sao sổ giao dịch.</summary>
public class CreditStatementMonthRow
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int TicketCount { get; set; }
    public decimal PayableKg { get; set; }
    public decimal GoodsAmount { get; set; }

    /// <summary>Đã trả = thanh toán + ứng trong tháng.</summary>
    public decimal PaidAmount { get; set; }

    /// <summary>Số dư công nợ cuối tháng (hoặc tới hôm nay với tháng hiện tại).</summary>
    public decimal EndBalance { get; set; }
}

public enum CreditStatementIssueOutcome
{
    Ok = 0,
    InvalidPeriod = 1,
    ConsentRequired = 2,
    TooManyPerDay = 3,
    Unavailable = 4
}

public class CreditStatementFormResult
{
    public FarmerLinkAccessResult Status { get; set; }
}

/// <summary>Nội dung trang in A4. Không có SĐT đầy đủ, toạ độ hay số CCCD.</summary>
public class CreditStatementModel
{
    public Guid FarmerId { get; set; }
    public string ReferenceNo { get; set; } = "";
    public string VerificationCode { get; set; } = "";
    public string TenantName { get; set; } = "";
    public string FarmerName { get; set; } = "";
    public string MaskedPhone { get; set; } = "";
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public List<CreditStatementMonthRow> Rows { get; set; } = new();
    public int TotalTicketCount { get; set; }
    public decimal TotalPayableKg { get; set; }
    public decimal TotalGoodsAmount { get; set; }
    public decimal TotalPaidAmount { get; set; }
    public decimal EndingBalance { get; set; }
}

public class CreditStatementIssueResult
{
    public FarmerLinkAccessResult Status { get; set; }
    public CreditStatementIssueOutcome Outcome { get; set; }
    public CreditStatementModel? Model { get; set; }
}

public enum CreditStatementVerifyStatus
{
    Invalid = 0,
    Valid = 1,
    Expired = 2,
    Revoked = 3
}

/// <summary>Kết quả xác minh công khai. Không có SĐT, không có tên đầy đủ.</summary>
public class CreditStatementVerifyResult
{
    public CreditStatementVerifyStatus Status { get; set; }
    public string? TenantName { get; set; }
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
    public decimal? TotalGoodsAmount { get; set; }
    public decimal? EndingBalance { get; set; }

    /// <summary>Chữ cái đầu của từng từ, ví dụ "N*** V*** A".</summary>
    public string? MaskedFarmerName { get; set; }
}

public class CreditStatementIssueDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public string ReferenceNo { get; set; } = "";
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public decimal TotalGoodsAmount { get; set; }
    public decimal TotalPaidAmount { get; set; }
    public decimal EndingBalance { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public CreditStatementVerifyStatus Status { get; set; }
}

public class RevokeCreditStatementInput
{
    public string? Reason { get; set; }
}
