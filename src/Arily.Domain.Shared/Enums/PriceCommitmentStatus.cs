namespace Arily.Enums;

/// <summary>P3-04: trạng thái giá hẹn. Expired không lưu, tính khi đọc (quá HarvestTo mà chưa Confirmed).</summary>
public enum PriceCommitmentStatus
{
    Draft = 0,
    Sent = 1,
    Confirmed = 2,
    Rejected = 3,
    Cancelled = 4,
    Expired = 5
}
