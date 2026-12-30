using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>
/// P3-07: một bản sao sổ giao dịch do nông dân tự xuất (có chữ ký HMAC). Chỉ lưu dấu vết để xác minh:
/// không lưu SĐT, toạ độ, CCCD. Arily không chấm điểm, không gửi cho ngân hàng.
/// </summary>
public class CreditStatementIssue : AggregateRoot<Guid>, IMultiTenant
{
    public const int ReferenceNoMaxLength = 30;
    public const int PayloadHashLength = 64;
    public const int SignatureMaxLength = 64;
    public const int RevokeReasonMaxLength = 300;
    public const int ValidDays = 90;

    public Guid? TenantId { get; set; }
    public Guid FarmerId { get; private set; }

    /// <summary>Số tham chiếu ST-yyyyMMdd-xxxxxxxx, duy nhất toàn hệ thống.</summary>
    public string ReferenceNo { get; private set; } = null!;

    public DateOnly PeriodFrom { get; private set; }
    public DateOnly PeriodTo { get; private set; }

    /// <summary>Tổng tiền hàng trong kỳ (VND). Lưu để trang xác minh hiển thị mà không tính lại.</summary>
    public decimal TotalGoodsAmount { get; private set; }

    /// <summary>Tổng đã trả (thanh toán + ứng) trong kỳ (VND).</summary>
    public decimal TotalPaidAmount { get; private set; }

    /// <summary>Số dư công nợ cuối kỳ (VND).</summary>
    public decimal EndingBalance { get; private set; }

    /// <summary>SHA-256 (hex thường) của JSON dữ liệu đã chuẩn hoá.</summary>
    public string PayloadHash { get; private set; } = null!;

    /// <summary>HMAC-SHA256 của JSON dữ liệu, mã hoá base32.</summary>
    public string Signature { get; private set; } = null!;

    public DateTime IssuedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public string? RevokeReason { get; private set; }

    protected CreditStatementIssue() { }

    public CreditStatementIssue(
        Guid id, Guid? tenantId, Guid farmerId, string referenceNo,
        DateOnly periodFrom, DateOnly periodTo,
        decimal totalGoodsAmount, decimal totalPaidAmount, decimal endingBalance,
        string payloadHash, string signature, DateTime issuedAt) : base(id)
    {
        if (string.IsNullOrWhiteSpace(referenceNo) || referenceNo.Length > ReferenceNoMaxLength
            || string.IsNullOrWhiteSpace(payloadHash) || string.IsNullOrWhiteSpace(signature))
            throw new BusinessException(ArilyDomainErrorCodes.CreditStatementNotFound);

        TenantId = tenantId;
        FarmerId = farmerId;
        ReferenceNo = referenceNo;
        PeriodFrom = periodFrom;
        PeriodTo = periodTo;
        TotalGoodsAmount = totalGoodsAmount;
        TotalPaidAmount = totalPaidAmount;
        EndingBalance = endingBalance;
        PayloadHash = payloadHash;
        Signature = signature;
        IssuedAt = issuedAt;
        ExpiresAt = issuedAt.AddDays(ValidDays);
    }

    public bool IsRevoked => RevokedAt.HasValue;

    public bool IsExpiredAt(DateTime now) => now >= ExpiresAt;

    public void Revoke(DateTime now, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessException(ArilyDomainErrorCodes.CreditStatementRevokeReasonRequired);
        if (RevokedAt.HasValue)
            throw new BusinessException(ArilyDomainErrorCodes.CreditStatementAlreadyRevoked);

        var text = reason.Trim();
        RevokedAt = now;
        RevokeReason = text.Length > RevokeReasonMaxLength ? text[..RevokeReasonMaxLength] : text;
    }
}
