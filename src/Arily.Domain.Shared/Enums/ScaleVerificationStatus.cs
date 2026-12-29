namespace Arily.Enums;

/// <summary>Tình trạng kiểm định của cân tại một ngày cụ thể.</summary>
public enum ScaleVerificationStatus
{
    /// <summary>Chưa có ngày hết hạn kiểm định.</summary>
    Unknown = 0,

    /// <summary>Còn hạn, hơn 30 ngày.</summary>
    Valid = 1,

    /// <summary>Còn hạn nhưng hết trong vòng 30 ngày (tính cả ngày hết hạn).</summary>
    ExpiringSoon = 2,

    /// <summary>Đã quá hạn kiểm định.</summary>
    Expired = 3
}
