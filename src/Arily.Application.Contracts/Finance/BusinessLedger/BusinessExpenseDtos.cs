using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Finance.BusinessLedger;

public class BusinessExpenseDto : FullAuditedEntityDto<Guid>
{
    public DateOnly ExpenseDate { get; set; }
    public BusinessExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public string? ReferenceNo { get; set; }
}

/// <summary>Kiểm tra chi tiết (số tiền, độ dài, nhóm) nằm ở domain để trả mã lỗi nghiệp vụ.</summary>
public class CreateUpdateBusinessExpenseDto
{
    public DateOnly ExpenseDate { get; set; }
    public BusinessExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public string? ReferenceNo { get; set; }
}

/// <summary>Lọc theo khoảng ngày (gồm cả hai đầu) và nhóm chi phí. Sắp xếp cố định: ngày mới nhất trước.</summary>
public class GetBusinessExpensesInput : PagedResultRequestDto
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public BusinessExpenseCategory? Category { get; set; }
}
