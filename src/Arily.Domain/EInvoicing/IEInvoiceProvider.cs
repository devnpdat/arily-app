using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Arily.EInvoicing;

/// <summary>Nhà cung cấp HĐĐT (VNPT, Viettel, MISA…). Bản khung chỉ có <see cref="FakeEInvoiceProvider"/>.</summary>
public interface IEInvoiceProvider
{
    string Name { get; }

    /// <summary>Phát hành hoá đơn. Gọi lại với cùng <see cref="EInvoiceIssueRequest.IdempotencyKey"/> không được tạo hoá đơn thứ hai.</summary>
    Task<EInvoiceIssueResult> IssueAsync(EInvoiceIssueRequest request, CancellationToken cancellationToken = default);

    /// <summary>Huỷ hoá đơn đã phát hành. Lỗi thì ném exception.</summary>
    Task CancelAsync(EInvoiceCancelRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Bên bán hoặc bên mua trên hoá đơn. Người mua không có MST (cá nhân, bán lẻ) thì <see cref="TaxCode"/> null.</summary>
public class EInvoiceParty
{
    public string? TaxCode { get; set; }
    public string Name { get; set; } = null!;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? BankAccount { get; set; }
}

public class EInvoiceLine
{
    public string ItemName { get; set; } = null!;

    /// <summary>Đơn vị tính, hiện luôn là "kg".</summary>
    public string Unit { get; set; } = "kg";

    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }

    /// <summary>Thành tiền chưa thuế, chưa chiết khấu.</summary>
    public decimal LineAmount { get; set; }

    /// <summary>Chiết khấu thương mại phân bổ cho dòng (trừ trước thuế).</summary>
    public decimal DiscountAmount { get; set; }

    /// <summary>"0%", "5%", "8%", "10%" hoặc "KCT" (không chịu thuế).</summary>
    public string VatRate { get; set; } = EInvoiceVatRate.NotTaxable;

    public decimal VatAmount { get; set; }
}

public static class EInvoiceVatRate
{
    public const string NotTaxable = "KCT";

    public static string From(decimal? vatRate)
        => vatRate.HasValue ? $"{decimal.Truncate(vatRate.Value)}%" : NotTaxable;
}

public class EInvoiceIssueRequest
{
    /// <summary>= EInvoice.IdempotencyKey, tất định theo đơn và lần xuất ("{orderId:N}-{generation}"). Giữ nguyên khi thử lại và khi dựng lại hoá đơn sau rollback.</summary>
    public string IdempotencyKey { get; set; } = null!;

    public EInvoiceParty Seller { get; set; } = null!;
    public EInvoiceParty Buyer { get; set; } = null!;
    public List<EInvoiceLine> Lines { get; set; } = new();

    public decimal TotalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal NetAmount { get; set; }
}

public class EInvoiceIssueResult
{
    public bool Success { get; private set; }
    public string? ProviderInvoiceId { get; private set; }
    public string? InvoiceSeries { get; private set; }
    public string? InvoiceNo { get; private set; }
    public DateTime? IssuedAt { get; private set; }
    public string? LookupCode { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? ErrorMessage { get; private set; }

    public static EInvoiceIssueResult Ok(
        string providerInvoiceId, string invoiceSeries, string invoiceNo, DateTime issuedAt, string? lookupCode)
        => new()
        {
            Success = true,
            ProviderInvoiceId = providerInvoiceId,
            InvoiceSeries = invoiceSeries,
            InvoiceNo = invoiceNo,
            IssuedAt = issuedAt,
            LookupCode = lookupCode
        };

    public static EInvoiceIssueResult Fail(string errorCode, string? errorMessage = null)
        => new() { Success = false, ErrorCode = errorCode, ErrorMessage = errorMessage };
}

public class EInvoiceCancelRequest
{
    public string IdempotencyKey { get; set; } = null!;
    public string? ProviderInvoiceId { get; set; }
    public string? InvoiceSeries { get; set; }
    public string? InvoiceNo { get; set; }
    public string Reason { get; set; } = null!;
}
