using System;
using System.Text.RegularExpressions;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.EInvoicing;

/// <summary>
/// Hoá đơn điện tử của một đơn bán (NĐ 123/2020, TT 78/2021). Mỗi đơn có tối đa 1 hoá đơn chưa huỷ.
/// Người mua và số tiền là snapshot lúc tạo: sửa khách hàng sau đó không đổi hoá đơn.
/// </summary>
public class EInvoice : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxAttempts = 5;
    public const int ProviderMaxLength = 50;
    public const int ProviderInvoiceIdMaxLength = 100;
    public const int InvoiceSeriesMaxLength = 20;
    public const int InvoiceNoMaxLength = 20;
    public const int LookupCodeMaxLength = 50;
    public const int LastErrorMaxLength = 1000;
    public const int BuyerTaxCodeMaxLength = 14;
    public const int BuyerNameMaxLength = 256;
    public const int CancelReasonMaxLength = 500;
    public const int IdempotencyKeyMaxLength = 64;

    private static readonly Regex UnsafeErrorChars = new("[^A-Za-z0-9_.:\\-]", RegexOptions.Compiled);

    public Guid? TenantId { get; private set; }
    public Guid SalesOrderId { get; private set; }
    public EInvoiceStatus Status { get; private set; }

    /// <summary>
    /// Khoá gửi provider, tất định theo đơn: "{SalesOrderId:N}-{generation}" (generation = số hoá đơn Cancelled trước đó của đơn).
    /// Không phụ thuộc Id của dòng này, nên nếu UoW rollback sau khi provider đã phát hành thì lần gọi sau vẫn dùng đúng khoá cũ.
    /// </summary>
    public string IdempotencyKey { get; private set; } = null!;

    public string Provider { get; private set; } = null!;
    public string? ProviderInvoiceId { get; private set; }
    public string? InvoiceSeries { get; private set; }
    public string? InvoiceNo { get; private set; }
    public DateTime? IssuedAt { get; private set; }
    public string? LookupCode { get; private set; }

    /// <summary>Chỉ chứa mã lỗi/loại lỗi đã lọc ký tự, không bao giờ chứa nội dung request hoặc thông điệp của provider (có thể có MST/SĐT).</summary>
    public string? LastError { get; private set; }

    /// <summary>Số lần gọi provider đã thất bại.</summary>
    public int AttemptCount { get; private set; }

    /// <summary>Thời điểm sớm nhất worker nền được thử lại (lùi theo lũy thừa). Null: chưa đặt hoặc đã phát hành.</summary>
    public DateTime? NextRetryAt { get; private set; }

    public string? BuyerTaxCode { get; private set; }
    public string? BuyerLegalName { get; private set; }
    public string BuyerName { get; private set; } = null!;

    public decimal TotalAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal NetAmount { get; private set; }

    public DateTime? CancelledAt { get; private set; }
    public string? CancelReason { get; private set; }

    protected EInvoice() { }

    public EInvoice(
        Guid id,
        Guid? tenantId,
        Guid salesOrderId,
        string idempotencyKey,
        string provider,
        string? buyerTaxCode,
        string? buyerLegalName,
        string buyerName,
        decimal totalAmount,
        decimal discountAmount,
        decimal vatAmount,
        decimal netAmount) : base(id)
    {
        TenantId = tenantId;
        SalesOrderId = salesOrderId;
        IdempotencyKey = Check.NotNullOrWhiteSpace(idempotencyKey, nameof(idempotencyKey), IdempotencyKeyMaxLength);
        Provider = Check.NotNullOrWhiteSpace(provider, nameof(provider), ProviderMaxLength);
        BuyerTaxCode = string.IsNullOrWhiteSpace(buyerTaxCode) ? null : buyerTaxCode.Trim();
        BuyerLegalName = string.IsNullOrWhiteSpace(buyerLegalName) ? null : buyerLegalName.Trim();
        BuyerName = Check.NotNullOrWhiteSpace(buyerName, nameof(buyerName), BuyerNameMaxLength);
        TotalAmount = totalAmount;
        DiscountAmount = discountAmount;
        VatAmount = vatAmount;
        NetAmount = netAmount;
        Status = EInvoiceStatus.Pending;
    }

    private static readonly int[] RetryBackoffMinutes = { 1, 5, 15, 60, 240 };

    /// <summary>Thời gian chờ trước lần thử lại sau <paramref name="failedAttempts"/> lần lỗi: 1, 5, 15, 60, rồi 240 phút.</summary>
    public static TimeSpan RetryBackoff(int failedAttempts)
    {
        var index = Math.Clamp(failedAttempts - 1, 0, RetryBackoffMinutes.Length - 1);
        return TimeSpan.FromMinutes(RetryBackoffMinutes[index]);
    }

    public bool CanRetry => (Status == EInvoiceStatus.Failed || Status == EInvoiceStatus.Pending) && AttemptCount < MaxAttempts;

    public void MarkIssued(string providerInvoiceId, string invoiceSeries, string invoiceNo, DateTime issuedAt, string? lookupCode)
    {
        Status = EInvoiceStatus.Issued;
        ProviderInvoiceId = Truncate(providerInvoiceId, ProviderInvoiceIdMaxLength);
        InvoiceSeries = Truncate(invoiceSeries, InvoiceSeriesMaxLength);
        InvoiceNo = Truncate(invoiceNo, InvoiceNoMaxLength);
        IssuedAt = issuedAt;
        LookupCode = Truncate(lookupCode, LookupCodeMaxLength);
        LastError = null;
        NextRetryAt = null;
    }

    public void MarkFailed(string? errorCode, DateTime? nextRetryAt = null)
    {
        Status = EInvoiceStatus.Failed;
        AttemptCount++;
        NextRetryAt = nextRetryAt;
        var code = UnsafeErrorChars.Replace(errorCode ?? string.Empty, string.Empty);
        LastError = Truncate(string.IsNullOrEmpty(code) ? "UNKNOWN" : code, LastErrorMaxLength);
    }

    public void MarkCancelled(string reason, DateTime cancelledAt)
    {
        Status = EInvoiceStatus.Cancelled;
        CancelledAt = cancelledAt;
        CancelReason = Truncate(reason.Trim(), CancelReasonMaxLength);
    }

    private static string? Truncate(string? value, int max)
        => value != null && value.Length > max ? value[..max] : value;
}
