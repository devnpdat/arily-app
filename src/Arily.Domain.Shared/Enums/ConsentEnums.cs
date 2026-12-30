namespace Arily.Enums;

/// <summary>Mục đích xử lý dữ liệu mà nông dân đồng ý (P1-09 §4.1). Mỗi mục đích một consent riêng, không gộp.</summary>
public enum ConsentPurpose
{
    TicketNotification = 1,
    DebtView = 2,
    PaymentQr = 3,
    Marketing = 4,
    PriceAlert = 5,
    DisputeUpdates = 6,

    /// <summary>Cho phép hiện vùng trồng và diện tích vườn trên trang truy xuất công khai /t/{token} (P3-01).</summary>
    Traceability = 7,

    /// <summary>Nông dân tự xuất bản sao sổ giao dịch có chữ ký để đưa cho tổ chức mình chọn (P3-07).</summary>
    CreditStatement = 8
}

/// <summary>Kênh liên lạc. Giai đoạn này dùng ZaloZns trước; SmsBrandname để sau.</summary>
public enum ConsentChannel
{
    Any = 0,
    ZaloZns = 1,
    SmsBrandname = 2,
    WebLink = 3,
    InApp = 4
}

/// <summary>Cách thu consent (hoặc cách rút consent).</summary>
public enum ConsentCollectedVia
{
    Paper = 1,
    InApp = 2,
    Link = 3,
    Verbal = 4,
    Import = 5
}
