using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>
/// P2-02: bảng kê thu mua hàng hoá nông sản không có hoá đơn (mẫu 02/TNDN, TT 20/2026/TT-BTC; thay 01/TNDN TT 78/2014).
/// Không lưu CCCD người bán (cột in để trống cho người lập ghi tay). Kỳ theo ngày giờ VN.
/// Dòng nằm ở <see cref="PurchaseStatementLine"/>, tách khỏi aggregate để tạo lại dòng khi còn Draft không phải sửa collection EF.
/// </summary>
public class PurchaseStatement : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int NoMaxLength = 30;
    public const int PlaceMaxLength = 300;
    public const int PreparedByNameMaxLength = 200;
    public const int MaxRangeDays = 366;
    public const int MaxLines = 5000;

    public Guid? TenantId { get; set; }

    /// <summary>Số bảng kê, duy nhất theo tenant: BK-{năm}-{4 chữ số}.</summary>
    public string No { get; private set; } = null!;

    public DateOnly PeriodFrom { get; private set; }
    public DateOnly PeriodTo { get; private set; }

    public PurchaseStatementStatus Status { get; private set; }

    /// <summary>Địa điểm thu mua (tuỳ chọn).</summary>
    public string? PlaceOfPurchase { get; private set; }

    public Guid? PreparedByUserId { get; private set; }
    public string? PreparedByName { get; private set; }

    /// <summary>Tổng tiền các dòng (VND, đã làm tròn).</summary>
    public decimal TotalAmount { get; private set; }

    public DateTime? LockedAt { get; private set; }

    protected PurchaseStatement() { }

    public PurchaseStatement(
        Guid id, Guid? tenantId, string no, DateOnly periodFrom, DateOnly periodTo,
        string? placeOfPurchase, Guid? preparedByUserId, string? preparedByName) : base(id)
    {
        if (string.IsNullOrWhiteSpace(no) || no.Length > NoMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementFieldInvalid);

        TenantId = tenantId;
        No = no;
        Status = PurchaseStatementStatus.Draft;
        PreparedByUserId = preparedByUserId;
        PreparedByName = Normalize(preparedByName, PreparedByNameMaxLength);
        SetHeader(periodFrom, periodTo, placeOfPurchase);
    }

    public void EnsureDraft()
    {
        if (Status != PurchaseStatementStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementLocked);
    }

    /// <summary>Chỉ khi Draft.</summary>
    public void UpdateHeader(DateOnly periodFrom, DateOnly periodTo, string? placeOfPurchase)
    {
        EnsureDraft();
        SetHeader(periodFrom, periodTo, placeOfPurchase);
    }

    /// <summary>Chỉ khi Draft. Gọi lại sau khi tạo lại dòng.</summary>
    public void SetTotal(decimal total)
    {
        EnsureDraft();
        TotalAmount = VndMoney.Round(total);
    }

    /// <summary>Draft → Locked.</summary>
    public void Lock(DateTime nowUtc)
    {
        EnsureDraft();
        Status = PurchaseStatementStatus.Locked;
        LockedAt = nowUtc;
    }

    private void SetHeader(DateOnly from, DateOnly to, string? place)
    {
        ValidateRange(from, to);
        PeriodFrom = from;
        PeriodTo = to;
        PlaceOfPurchase = Normalize(place, PlaceMaxLength);
    }

    public static void ValidateRange(DateOnly from, DateOnly to)
    {
        if (from > to || to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementRangeInvalid);
    }

    private static string? Normalize(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var v = value.Trim();
        if (v.Length > maxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementFieldInvalid);
        return v;
    }
}
