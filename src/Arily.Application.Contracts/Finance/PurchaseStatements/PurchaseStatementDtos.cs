using System;
using System.Collections.Generic;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Finance.PurchaseStatements;

public class PurchaseStatementLineDto
{
    public int LineNo { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string SellerName { get; set; } = string.Empty;
    public string? SellerAddress { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public decimal QuantityKg { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
}

public class PurchaseStatementDto : EntityDto<Guid>
{
    public string No { get; set; } = string.Empty;
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public PurchaseStatementStatus Status { get; set; }
    public string? PlaceOfPurchase { get; set; }
    public Guid? PreparedByUserId { get; set; }
    public string? PreparedByName { get; set; }
    public decimal TotalAmount { get; set; }
    public int LineCount { get; set; }
    public DateTime? LockedAt { get; set; }
    public DateTime CreationTime { get; set; }

    /// <summary>Chỉ có khi lấy chi tiết (Get), danh sách để trống.</summary>
    public List<PurchaseStatementLineDto> Lines { get; set; } = new();
}

/// <summary>Kỳ theo ngày giờ VN, tối đa 366 ngày. Dùng cho cả tạo mới và tạo lại dòng của bản nháp.</summary>
public class CreatePurchaseStatementDto
{
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public string? PlaceOfPurchase { get; set; }
}

public class GetPurchaseStatementListInput : PagedResultRequestDto
{
    public PurchaseStatementStatus? Status { get; set; }
}

/// <summary>Thông tin người mua in trên HTML. Không lưu trong hệ thống: nhập lúc xuất, bỏ trống thì để chấm cho người lập ghi tay.</summary>
public class PurchaseStatementBuyerInfo
{
    public string? Name { get; set; }
    public string? Address { get; set; }
    public string? TaxCode { get; set; }
}
