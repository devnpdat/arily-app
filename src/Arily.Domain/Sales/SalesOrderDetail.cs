using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Arily.Sales;

/// <summary>Dòng chi tiết của đơn bán hàng</summary>
public class SalesOrderDetail : Entity<Guid>, IMultiTenant
{
    /// <summary>Các mức thuế suất VAT được phép (đơn vị %). Không kể "không chịu thuế" (null).</summary>
    public static readonly decimal[] AllowedVatRates = { 0m, 5m, 8m, 10m };

    public Guid? TenantId { get; private set; }
    public Guid SalesOrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? LotId { get; private set; }

    /// <summary>Số lượng (kg), &gt; 0</summary>
    public decimal QuantityKg { get; private set; }

    /// <summary>Đơn giá (VND/kg), ≥ 0</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>Thuế suất VAT (%): 0, 5, 8 hoặc 10; null = không chịu thuế (KCT), khác 0%.</summary>
    public decimal? VatRate { get; private set; }

    /// <summary>Thành tiền chưa VAT, chưa chiết khấu = làm tròn(QuantityKg × UnitPrice)</summary>
    public decimal LineAmount { get; private set; }

    /// <summary>Phần chiết khấu thương mại cấp đơn được phân bổ cho dòng này (VND).</summary>
    public decimal DiscountAllocated { get; private set; }

    /// <summary>Tiền VAT = làm tròn((LineAmount - DiscountAllocated) × VatRate / 100); KCT thì 0.</summary>
    public decimal VatAmount { get; private set; }

    protected SalesOrderDetail() { }

    public SalesOrderDetail(
        Guid id,
        Guid? tenantId,
        Guid salesOrderId,
        Guid productId,
        Guid? lotId,
        decimal quantityKg,
        decimal unitPrice,
        decimal? vatRate) : base(id)
    {
        if (quantityKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderDetailQuantityInvalid);
        if (unitPrice < 0)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderDetailUnitPriceInvalid);
        if (vatRate.HasValue && Array.IndexOf(AllowedVatRates, vatRate.Value) < 0)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderVatRateInvalid);

        TenantId = tenantId;
        SalesOrderId = salesOrderId;
        ProductId = productId;
        LotId = lotId;
        QuantityKg = quantityKg;
        UnitPrice = unitPrice;
        VatRate = vatRate;
        LineAmount = VndMoney.Round(quantityKg * unitPrice);
        DiscountAllocated = 0m;
        VatAmount = ComputeVat(0m);
    }

    /// <summary>VAT của dòng nếu được phân bổ <paramref name="discountAllocated"/>. Không đổi trạng thái.</summary>
    public decimal ComputeVat(decimal discountAllocated)
        => VatRate.HasValue
            ? VndMoney.Round((LineAmount - discountAllocated) * VatRate.Value / 100m)
            : 0m;

    /// <summary>Gán phần chiết khấu phân bổ (0..LineAmount) và tính lại VAT.</summary>
    public void ApplyDiscountAllocation(decimal discountAllocated)
    {
        if (discountAllocated < 0 || discountAllocated > LineAmount)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderDiscountInvalid);
        DiscountAllocated = discountAllocated;
        VatAmount = ComputeVat(discountAllocated);
    }
}
