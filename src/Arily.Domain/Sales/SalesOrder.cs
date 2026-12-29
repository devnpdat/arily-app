using System;
using System.Collections.Generic;
using System.Linq;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Sales;

/// <summary>Đơn bán hàng cho khách</summary>
public class SalesOrder : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public string OrderNo { get; set; } = null!;
    public Guid CustomerId { get; set; }
    public DateTime OrderDate { get; set; }
    public DateTime? DeliveryDate { get; set; }

    /// <summary>Tổng tiền hàng chưa VAT = tổng LineAmount</summary>
    public decimal TotalAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }

    /// <summary>Tổng VAT = tổng VatAmount các dòng</summary>
    public decimal VatAmount { get; private set; }

    /// <summary>Phải thu = TotalAmount - DiscountAmount + VatAmount</summary>
    public decimal NetAmount { get; private set; }
    public decimal PaidAmount { get; private set; }

    /// <summary>Còn nợ = NetAmount - PaidAmount</summary>
    public decimal DebtAmount { get; private set; }

    public SalesPaymentMethod PaymentMethod { get; set; } = SalesPaymentMethod.Cash;

    public List<SalesOrderDetail> Details { get; private set; } = new();

    /// <summary>
    /// Thay toàn bộ dòng chi tiết bằng <paramref name="details"/> và tính lại mọi tổng.
    /// Ném lỗi nếu chiết khấu &lt; 0 hoặc &gt; tổng tiền hàng; khi lỗi thì không đổi gì.
    /// </summary>
    public void RecalculateFromDetails(IEnumerable<SalesOrderDetail> details, decimal discountAmount)
    {
        Check.NotNull(details, nameof(details));
        var lines = details.ToList();

        var total = lines.Sum(x => x.LineAmount);
        var discount = VndMoney.Round(discountAmount);
        if (discount < 0 || discount > total)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderDiscountInvalid);

        // Chiết khấu thương mại trừ trước thuế: phân bổ xuống dòng rồi mới tính VAT.
        var allocations = AllocateDiscount(lines, discount);
        var vat = 0m;
        for (var i = 0; i < lines.Count; i++)
            vat += lines[i].ComputeVat(allocations[i]);

        var net = total - discount + vat;
        if (net < PaidAmount)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderNetBelowPaid);

        // Mọi kiểm tra đã qua: bắt đầu đổi trạng thái.
        for (var i = 0; i < lines.Count; i++)
            lines[i].ApplyDiscountAllocation(allocations[i]);

        Details.Clear();
        Details.AddRange(lines);

        TotalAmount = total;
        DiscountAmount = discount;
        VatAmount = vat;
        NetAmount = net;
        DebtAmount = NetAmount - PaidAmount;
    }

    /// <summary>
    /// Phân bổ chiết khấu theo tỷ lệ LineAmount, làm tròn VND; phần dư dồn vào dòng lớn nhất
    /// (nếu dòng đó không đủ chỗ thì tràn sang dòng lớn kế tiếp) để tổng phân bổ đúng bằng chiết khấu.
    /// </summary>
    private static decimal[] AllocateDiscount(IReadOnlyList<SalesOrderDetail> lines, decimal discount)
    {
        var result = new decimal[lines.Count];
        var total = lines.Sum(x => x.LineAmount);
        if (discount == 0m || total == 0m) return result;

        for (var i = 0; i < lines.Count; i++)
            result[i] = VndMoney.Round(discount * lines[i].LineAmount / total);

        var remainder = discount - result.Sum();
        if (remainder == 0m) return result;

        var order = Enumerable.Range(0, lines.Count)
            .OrderByDescending(i => lines[i].LineAmount)
            .ThenBy(i => i);
        foreach (var i in order)
        {
            if (remainder == 0m) break;
            var step = remainder > 0
                ? Math.Min(remainder, lines[i].LineAmount - result[i])
                : Math.Max(remainder, -result[i]);
            result[i] += step;
            remainder -= step;
        }

        return result;
    }

    /// <summary>Đặt tổng tiền và chiết khấu (làm tròn VND), tính lại NetAmount và DebtAmount. Dùng cho code cũ; luồng mới dùng RecalculateFromDetails.</summary>
    public void SetAmounts(decimal totalAmount, decimal discountAmount)
    {
        TotalAmount = VndMoney.Round(totalAmount);
        DiscountAmount = VndMoney.Round(discountAmount);
        NetAmount = TotalAmount - DiscountAmount + VatAmount;
        DebtAmount = NetAmount - PaidAmount;
    }

    /// <summary>Đặt số đã thanh toán (làm tròn VND), tính lại DebtAmount.</summary>
    public void SetPaidAmount(decimal paidAmount)
    {
        var paid = VndMoney.Round(paidAmount);
        if (paid < 0 || paid > NetAmount)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderPaidAmountInvalid);

        PaidAmount = paid;
        DebtAmount = NetAmount - PaidAmount;
    }

    public SalesOrderStatus Status { get; set; }
    public string? Note { get; set; }

    /// <summary>Thời điểm đã trừ tồn kho theo lô khi giao hàng; null nếu chưa trừ (kể cả đơn không có dòng nào gắn lô).</summary>
    public DateTime? StockIssuedAt { get; private set; }

    public void MarkStockIssued(DateTime at) => StockIssuedAt = at;

    protected SalesOrder() { }

    public SalesOrder(Guid id, Guid? tenantId, string orderNo, Guid customerId, DateTime orderDate) : base(id)
    {
        TenantId = tenantId;
        OrderNo = orderNo;
        CustomerId = customerId;
        OrderDate = orderDate;
        Status = SalesOrderStatus.Draft;
    }
}
