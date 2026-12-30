using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.EInvoicing;

public class EInvoiceDto : FullAuditedEntityDto<Guid>
{
    public Guid? TenantId { get; set; }
    public Guid SalesOrderId { get; set; }
    public EInvoiceStatus Status { get; set; }

    public string Provider { get; set; } = null!;
    public string? ProviderInvoiceId { get; set; }
    public string? InvoiceSeries { get; set; }
    public string? InvoiceNo { get; set; }
    public DateTime? IssuedAt { get; set; }
    public string? LookupCode { get; set; }
    public string? LastError { get; set; }
    public int AttemptCount { get; set; }

    public string? BuyerTaxCode { get; set; }
    public string? BuyerLegalName { get; set; }
    public string BuyerName { get; set; } = null!;

    public decimal TotalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal NetAmount { get; set; }

    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
}

public class GetEInvoiceListInput : PagedAndSortedResultRequestDto
{
    public Guid? SalesOrderId { get; set; }
    public EInvoiceStatus? Status { get; set; }
}

/// <summary>Thông tin người bán trên hoá đơn điện tử của tenant hiện tại.</summary>
public class EInvoiceSellerSettingsDto
{
    [System.ComponentModel.DataAnnotations.StringLength(256)]
    public string? Name { get; set; }

    /// <summary>10 số, 13 số hoặc "10 số-3 số". Lưu dạng chuẩn hoá.</summary>
    [System.ComponentModel.DataAnnotations.StringLength(20)]
    public string? TaxCode { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? Address { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(30)]
    public string? Phone { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(256)]
    public string? Email { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(100)]
    public string? BankAccount { get; set; }
}

public class CancelEInvoiceInput
{
    public string Reason { get; set; } = null!;
}
