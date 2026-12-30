using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>
/// Lệnh trả tiền cho nông dân bằng QR. Hệ thống chỉ sinh chuỗi QR; thương lái tự chuyển khoản
/// rồi xác nhận đã trả. Xác nhận mới ghi sổ công nợ (qua FarmerPayment).
/// </summary>
public class FarmerPaymentIntent : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxPaymentRefLength = 25;
    public const int MaxBankReferenceLength = 100;
    public const int MaxClientRequestIdLength = 64;
    public const int MaxAccountSnapshotLength = 500;

    public Guid? TenantId { get; set; }
    public Guid FarmerId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public Guid BankAccountId { get; set; }

    /// <summary>Ảnh chụp BIN + 4 số cuối + tên chủ TK lúc tạo (JSON, không chứa số TK đầy đủ)</summary>
    public string AccountSnapshotJson { get; set; } = default!;

    /// <summary>Số tiền theo QR (VND nguyên, dương)</summary>
    public decimal Amount { get; private set; }

    /// <summary>Mã tham chiếu, đồng thời là nội dung chuyển khoản (A-Z0-9, ≤ 25 ký tự)</summary>
    public string PaymentRef { get; private set; } = default!;

    public PaymentIntentStatus Status { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    public DateTime? ConfirmedAt { get; private set; }
    public Guid? ConfirmedByUserId { get; private set; }

    /// <summary>Số tiền thực tế đã trả lúc xác nhận (mặc định = số tiền QR)</summary>
    public decimal? PaidAmount { get; private set; }

    public DateTime? PaidAt { get; private set; }
    public Guid? FarmerPaymentId { get; private set; }
    public string? BankReference { get; private set; }
    public string ClientRequestId { get; private set; } = default!;

    protected FarmerPaymentIntent() { }

    public FarmerPaymentIntent(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        Guid? purchaseOrderId,
        Guid bankAccountId,
        string accountSnapshotJson,
        decimal amount,
        string paymentRef,
        DateTime expiresAt,
        string clientRequestId) : base(id)
    {
        var rounded = VndMoney.Round(amount);
        if (rounded <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentAmountMustBePositive);

        TenantId = tenantId;
        FarmerId = farmerId;
        PurchaseOrderId = purchaseOrderId;
        BankAccountId = bankAccountId;
        AccountSnapshotJson = accountSnapshotJson;
        Amount = rounded;
        PaymentRef = paymentRef;
        ExpiresAt = expiresAt;
        ClientRequestId = clientRequestId;
        Status = PaymentIntentStatus.Pending;
    }

    public bool IsExpiredAt(DateTime now) => Status == PaymentIntentStatus.Pending && now >= ExpiresAt;

    /// <summary>Pending quá hạn → Expired. Trả true nếu có đổi trạng thái.</summary>
    public bool MarkExpiredIfDue(DateTime now)
    {
        if (!IsExpiredAt(now)) return false;
        Status = PaymentIntentStatus.Expired;
        return true;
    }

    /// <summary>
    /// Ẩn danh hoá ảnh chụp tài khoản: giữ BIN và 4 số cuối, thay tên chủ TK. Giữ nguyên tên khoá JSON, số tiền và trạng thái.
    /// </summary>
    public void AnonymizeAccountSnapshot(string holderName)
    {
        string bin = "", last4 = "";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(AccountSnapshotJson);
            if (doc.RootElement.TryGetProperty("Bin", out var b)) bin = b.GetString() ?? "";
            if (doc.RootElement.TryGetProperty("Last4", out var l)) last4 = l.GetString() ?? "";
        }
        catch (System.Text.Json.JsonException)
        {
            // Snapshot hỏng: vẫn ghi đè để không giữ lại tên cũ.
        }

        AccountSnapshotJson = System.Text.Json.JsonSerializer.Serialize(new { Bin = bin, Last4 = last4, Holder = holderName });
    }

    public void Cancel()
    {
        if (Status != PaymentIntentStatus.Pending)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentInvalidStatus).WithData("Status", Status);
        Status = PaymentIntentStatus.Cancelled;
    }

    public void Confirm(
        DateTime now,
        Guid? userId,
        decimal paidAmount,
        DateTime paidAt,
        string? bankReference,
        Guid farmerPaymentId)
    {
        if (Status != PaymentIntentStatus.Pending)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentInvalidStatus).WithData("Status", Status);
        if (now >= ExpiresAt)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentExpired);
        var rounded = VndMoney.Round(paidAmount);
        if (rounded <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentAmountMustBePositive);
        if (bankReference != null && bankReference.Length > MaxBankReferenceLength)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentBankReferenceTooLong);

        Status = PaymentIntentStatus.Confirmed;
        ConfirmedAt = now;
        ConfirmedByUserId = userId;
        PaidAmount = rounded;
        PaidAt = paidAt;
        BankReference = bankReference;
        FarmerPaymentId = farmerPaymentId;
    }
}
