using System;
using System.Collections.Generic;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>Phiếu thu mua từ nông dân</summary>
public class PurchaseOrder : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public Guid SessionId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid? GardenId { get; set; }
    public Guid ProductId { get; set; }
    public string OrderNo { get; set; } = null!;
    public DateTime PurchaseDate { get; set; }

    /// <summary>Sản lượng ước tính (kg)</summary>
    public decimal ExpectedQuantityKg { get; set; }

    /// <summary>Đơn giá (VND/kg)</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Tổng tiền hàng</summary>
    public decimal GrossAmount { get; set; }

    /// <summary>Tổng tạm ứng</summary>
    public decimal AdvanceAmount { get; set; }

    /// <summary>Tiền trừ hao hụt</summary>
    public decimal LossAmount { get; set; }

    /// <summary>Tiền còn phải trả nông dân</summary>
    public decimal NetPayableAmount { get; set; }

    public PurchaseOrderStatus Status { get; private set; }
    public string? Note { get; set; }

    /// <summary>Lý do huỷ (bắt buộc khi huỷ, tối đa 500 ký tự)</summary>
    public string? CancelReason { get; private set; }

    public DateTime? CancelledTime { get; private set; }

    public const int CancelReasonMaxLength = 500;

    public List<PurchaseOrderDetail> Details { get; private set; } = new();

    protected PurchaseOrder() { }

    public PurchaseOrder(Guid id, Guid? tenantId, Guid sessionId, Guid farmerId, Guid productId, string orderNo, DateTime purchaseDate) : base(id)
    {
        TenantId = tenantId;
        SessionId = sessionId;
        FarmerId = farmerId;
        ProductId = productId;
        OrderNo = orderNo;
        PurchaseDate = purchaseDate;
        Status = PurchaseOrderStatus.Draft;
    }

    /// <summary>Draft → Confirmed.</summary>
    public void Confirm()
    {
        EnsureStatus(PurchaseOrderStatus.Confirmed, PurchaseOrderStatus.Draft);
        Status = PurchaseOrderStatus.Confirmed;
    }

    /// <summary>Confirmed → Completed.</summary>
    public void Complete()
    {
        EnsureStatus(PurchaseOrderStatus.Completed, PurchaseOrderStatus.Confirmed);
        Status = PurchaseOrderStatus.Completed;
    }

    /// <summary>Draft | Confirmed → Cancelled. Lý do bắt buộc.</summary>
    public void Cancel(string reason, DateTime? cancelledTime = null)
    {
        EnsureStatus(PurchaseOrderStatus.Cancelled, PurchaseOrderStatus.Draft, PurchaseOrderStatus.Confirmed);

        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderCancelReasonRequired);

        var trimmed = reason.Trim();
        if (trimmed.Length > CancelReasonMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderCancelReasonTooLong);

        Status = PurchaseOrderStatus.Cancelled;
        CancelReason = trimmed;
        CancelledTime = cancelledTime ?? DateTime.UtcNow;
    }

    private void EnsureStatus(PurchaseOrderStatus target, params PurchaseOrderStatus[] allowedFrom)
    {
        if (Array.IndexOf(allowedFrom, Status) < 0)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderInvalidStatusTransition)
                .WithData("From", Status)
                .WithData("To", target);
    }
}
