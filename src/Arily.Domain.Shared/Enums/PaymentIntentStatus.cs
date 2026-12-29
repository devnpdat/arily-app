namespace Arily.Enums;

/// <summary>Trạng thái lệnh trả tiền bằng QR</summary>
public enum PaymentIntentStatus
{
    Pending = 0,
    Confirmed = 1,
    Cancelled = 2,
    Expired = 3
}
