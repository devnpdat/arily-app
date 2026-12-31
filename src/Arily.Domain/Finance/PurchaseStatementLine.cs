using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>
/// Một dòng bảng kê = một đơn mua. Dữ liệu được chụp lại lúc tạo (không đọc lại đơn khi xuất) để bảng kê đã khoá không đổi.
/// </summary>
public class PurchaseStatementLine : Entity<Guid>, IMultiTenant
{
    public const int SellerNameMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int ItemNameMaxLength = 200;

    public Guid? TenantId { get; set; }
    public Guid StatementId { get; private set; }
    public int LineNo { get; private set; }
    public Guid PurchaseOrderId { get; private set; }

    /// <summary>Ngày mua theo giờ VN.</summary>
    public DateOnly PurchaseDate { get; private set; }

    public string SellerName { get; private set; } = string.Empty;
    public string? SellerAddress { get; private set; }
    public string ItemName { get; private set; } = string.Empty;
    public decimal QuantityKg { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal Amount { get; private set; }

    /// <summary>
    /// Bằng PurchaseOrderId khi bảng kê đã Locked, null khi Draft. Unique index (TenantId, LockedPurchaseOrderId)
    /// lọc NOT NULL bảo đảm một đơn chỉ thuộc tối đa một bảng kê đã khoá, kể cả khi hai request khoá đồng thời.
    /// </summary>
    public Guid? LockedPurchaseOrderId { get; private set; }

    protected PurchaseStatementLine() { }

    public PurchaseStatementLine(
        Guid id, Guid? tenantId, Guid statementId, int lineNo, Guid purchaseOrderId, DateOnly purchaseDate,
        string sellerName, string? sellerAddress, string itemName,
        decimal quantityKg, decimal unitPrice, decimal amount) : base(id)
    {
        TenantId = tenantId;
        StatementId = statementId;
        LineNo = lineNo;
        PurchaseOrderId = purchaseOrderId;
        PurchaseDate = purchaseDate;
        SellerName = Cut(sellerName, SellerNameMaxLength) ?? string.Empty;
        SellerAddress = Cut(sellerAddress, AddressMaxLength);
        ItemName = Cut(itemName, ItemNameMaxLength) ?? string.Empty;
        QuantityKg = quantityKg;
        UnitPrice = unitPrice;
        Amount = VndMoney.Round(amount);
    }

    public void MarkLocked() => LockedPurchaseOrderId = PurchaseOrderId;

    /// <summary>Ẩn danh người bán theo yêu cầu NĐ 13 (kể cả bảng kê đã khoá). Số lượng, giá, tiền giữ nguyên để đối soát.</summary>
    public void AnonymizeSeller(string anonymizedName)
    {
        SellerName = Cut(anonymizedName, SellerNameMaxLength) ?? string.Empty;
        SellerAddress = null;
    }

    private static string? Cut(string? v, int max)
    {
        if (string.IsNullOrWhiteSpace(v))
            return null;
        v = v.Trim();
        return v.Length > max ? v[..max] : v;
    }
}
