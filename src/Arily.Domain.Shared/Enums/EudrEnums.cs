namespace Arily.Enums;

/// <summary>Cách vườn tự khai "không chuyển đổi rừng sau 31/12/2020" (P3-03). Giấy/miệng bắt buộc có EvidenceRef.</summary>
public enum DeforestationDeclarationSource
{
    Paper = 1,
    Verbal = 2,
    App = 3
}

/// <summary>Mức của vấn đề khi kiểm tra sẵn sàng EUDR của lô.</summary>
public enum EudrIssueSeverity
{
    /// <summary>Thiếu dữ liệu bắt buộc: lô chưa đủ hồ sơ địa lý.</summary>
    Blocker = 1,

    /// <summary>Nên bổ sung nhưng không chặn.</summary>
    Warning = 2
}
