using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>Chi phí kinh doanh (vận chuyển, nhân công, thuê kho...) của hộ kinh doanh, dùng cho sổ doanh thu.</summary>
public class BusinessExpense : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxNoteLength = 500;
    public const int MaxReferenceNoLength = 100;

    public Guid? TenantId { get; set; }
    public DateOnly ExpenseDate { get; private set; }
    public BusinessExpenseCategory Category { get; private set; }

    /// <summary>Số tiền VND (làm tròn đồng), luôn &gt; 0.</summary>
    public decimal Amount { get; private set; }
    public string? Note { get; private set; }
    public string? ReferenceNo { get; private set; }

    protected BusinessExpense() { }

    public BusinessExpense(
        Guid id, Guid? tenantId, DateOnly expenseDate, BusinessExpenseCategory category,
        decimal amount, string? note, string? referenceNo) : base(id)
    {
        TenantId = tenantId;
        Update(expenseDate, category, amount, note, referenceNo);
    }

    /// <summary>Đặt lại toàn bộ thông tin. Kiểm tra xong mới gán nên lỗi không để bản ghi nửa vời.</summary>
    public void Update(DateOnly expenseDate, BusinessExpenseCategory category, decimal amount, string? note, string? referenceNo)
    {
        if (expenseDate == default)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessExpenseDateInvalid);
        if (!Enum.IsDefined(category))
            throw new BusinessException(ArilyDomainErrorCodes.BusinessExpenseCategoryInvalid);

        var rounded = VndMoney.Round(amount);
        if (rounded <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessExpenseAmountInvalid);

        var n = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (n != null && n.Length > MaxNoteLength)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessExpenseNoteTooLong);

        var r = string.IsNullOrWhiteSpace(referenceNo) ? null : referenceNo.Trim();
        if (r != null && r.Length > MaxReferenceNoLength)
            throw new BusinessException(ArilyDomainErrorCodes.BusinessExpenseReferenceNoTooLong);

        ExpenseDate = expenseDate;
        Category = category;
        Amount = rounded;
        Note = n;
        ReferenceNo = r;
    }
}
