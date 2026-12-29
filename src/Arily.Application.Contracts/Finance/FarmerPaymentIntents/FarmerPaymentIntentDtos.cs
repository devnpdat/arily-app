using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.Application.Services;

namespace Arily.Finance.FarmerPaymentIntents;

public class CreateFarmerPaymentIntentDto
{
    [Required]
    public Guid FarmerId { get; set; }

    public Guid? PurchaseOrderId { get; set; }

    [Range(1, 1000000000)]
    public decimal Amount { get; set; }

    /// <summary>Bỏ trống: dùng tài khoản mặc định của nông dân</summary>
    public Guid? BankAccountId { get; set; }

    [Required, StringLength(64)]
    public string ClientRequestId { get; set; } = default!;
}

public class ConfirmFarmerPaymentIntentDto
{
    /// <summary>Số tiền thực trả. Bỏ trống: bằng số tiền trong QR.</summary>
    [Range(1, 1000000000)]
    public decimal? PaidAmount { get; set; }

    /// <summary>Bỏ trống: giờ hiện tại</summary>
    public DateTime? PaidAt { get; set; }

    [StringLength(100)]
    public string? BankReference { get; set; }
}

public class FarmerPaymentIntentDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public string PaymentRef { get; set; } = default!;
    public decimal Amount { get; set; }

    /// <summary>Pending quá hạn được trả là Expired</summary>
    public PaymentIntentStatus Status { get; set; }

    public DateTime ExpiresAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public decimal? PaidAmount { get; set; }
    public Guid? FarmerPaymentId { get; set; }
    public string? BankName { get; set; }
    public string AccountNumberMasked { get; set; } = default!;
    public string AccountHolderName { get; set; } = default!;
}

/// <summary>Chỉ endpoint GetQr trả DTO này. Chuỗi QR chứa số tài khoản đầy đủ nên không lưu DB, dựng lại mỗi lần.</summary>
public class FarmerPaymentIntentQrDto
{
    public Guid IntentId { get; set; }
    public string PaymentRef { get; set; } = default!;
    public decimal Amount { get; set; }
    public string AmountInWords { get; set; } = default!;
    public string QrPayload { get; set; } = default!;
    public DateTime ExpiresAt { get; set; }
    public string? BankName { get; set; }
    public string AccountNumberLast4 { get; set; } = default!;
    public string AccountHolderName { get; set; } = default!;
}

public class PaymentReceiptDto
{
    /// <summary>Mã biên nhận (= PaymentRef)</summary>
    public string Code { get; set; } = default!;

    public Guid IntentId { get; set; }
    public DateTime PaidAt { get; set; }
    public Guid FarmerId { get; set; }
    public string FarmerName { get; set; } = default!;
    public decimal Amount { get; set; }
    public string AmountInWords { get; set; } = default!;
    public string? BankName { get; set; }
    public string AccountNumberMasked { get; set; } = default!;
    public string AccountHolderName { get; set; } = default!;
    public string? BankReference { get; set; }
    public Guid? ConfirmedByUserId { get; set; }
}

public interface IFarmerPaymentIntentAppService : IApplicationService
{
    Task<FarmerPaymentIntentDto> CreateAsync(CreateFarmerPaymentIntentDto input);
    Task<FarmerPaymentIntentDto> GetAsync(Guid id);

    /// <summary>Lấy lại chuỗi QR của lệnh (đang Pending, chưa hết hạn)</summary>
    Task<FarmerPaymentIntentQrDto> GetQrAsync(Guid id);

    Task<FarmerPaymentIntentDto> ConfirmAsync(Guid id, ConfirmFarmerPaymentIntentDto input);
    Task<FarmerPaymentIntentDto> CancelAsync(Guid id);
    Task<PaymentReceiptDto> GetReceiptAsync(Guid id);
}
