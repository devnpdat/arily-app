using System;
using Arily.Enums;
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

    public decimal TotalAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal PaidAmount { get; private set; }

    /// <summary>Còn nợ = NetAmount - PaidAmount</summary>
    public decimal DebtAmount { get; private set; }

    /// <summary>Đặt tổng tiền và chiết khấu (làm tròn VND), tính lại NetAmount và DebtAmount.</summary>
    public void SetAmounts(decimal totalAmount, decimal discountAmount)
    {
        TotalAmount = VndMoney.Round(totalAmount);
        DiscountAmount = VndMoney.Round(discountAmount);
        NetAmount = TotalAmount - DiscountAmount;
        DebtAmount = NetAmount - PaidAmount;
    }

    /// <summary>Đặt số đã thanh toán (làm tròn VND), tính lại DebtAmount.</summary>
    public void SetPaidAmount(decimal paidAmount)
    {
        PaidAmount = VndMoney.Round(paidAmount);
        DebtAmount = NetAmount - PaidAmount;
    }

    public SalesOrderStatus Status { get; set; }
    public string? Note { get; set; }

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
