using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Finance.FarmerPayments;

public class FarmerPaymentDto : FullAuditedEntityDto<Guid>
{
    public Guid FarmerId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public DateTime PaidAt { get; set; }
    public string? BankReference { get; set; }
    public string? Note { get; set; }
    public string? ClientRequestId { get; set; }

    /// <summary>
    /// Chỉ cảnh báo, không lưu DB, chỉ tính khi trả về từ Create: true khi trả tiền mặt và khoản này, hoặc tổng tiền mặt
    /// trong ngày (giờ VN) cho cùng nông dân, từ ngưỡng App:Payments:NonCashThresholdVnd (NĐ 320/2025/NĐ-CP).
    /// </summary>
    public bool CashOverNonCashThreshold { get; set; }
}
