namespace Arily.Enums;

/// <summary>Phạm vi của link nông dân (P1-02). Lát 1 chỉ có xem công nợ.</summary>
public enum FarmerLinkScope
{
    DebtView = 1
}

/// <summary>Kết quả mỗi lần mở link, ghi vào FarmerLinkAccessLog.</summary>
public enum FarmerLinkAccessResult
{
    Ok = 1,
    Expired = 2,
    Revoked = 3,
    NotFound = 4,
    RateLimited = 5,
    NoConsent = 6
}
