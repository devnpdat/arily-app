using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.PurchaseAdvances;

public class PurchaseAdvanceDto : FullAuditedEntityDto<Guid>
{
    public Guid PurchaseOrderId { get; set; }
    public Guid FarmerId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public DateTime AdvancedAt { get; set; }
    public string? Note { get; set; }
    public string? ClientRequestId { get; set; }

    /// <summary>
    /// Chỉ cảnh báo, không lưu DB, chỉ tính khi trả về từ Create: true khi tạm ứng tiền mặt và khoản này, hoặc tổng tiền mặt
    /// trong ngày (giờ VN) cho cùng nông dân, từ ngưỡng App:Payments:NonCashThresholdVnd (NĐ 320/2025/NĐ-CP).
    /// </summary>
    public bool CashOverNonCashThreshold { get; set; }
}
