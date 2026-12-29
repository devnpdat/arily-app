using System;
using Volo.Abp;

namespace Arily.Crm;

/// <summary>
/// Chuẩn hoá mã vùng trồng (PUC), mã cơ sở đóng gói (PHC) và thị trường đích (P3-02).
/// Mã: Trim + ToUpperInvariant, chỉ nhận [A-Z0-9-./_], tối đa 50 ký tự. Rỗng sau Trim = null.
/// </summary>
public static class ExportCodeNormalizer
{
    public const int MaxCodeLength = 50;

    public static string? NormalizeGrowingAreaCode(string? value) =>
        NormalizeCode(value, ArilyDomainErrorCodes.GrowingAreaCodeInvalid);

    public static string? NormalizePackingHouseCode(string? value) =>
        NormalizeCode(value, ArilyDomainErrorCodes.PackingHouseCodeInvalid);

    /// <summary>ISO 3166-1 alpha-2: đúng 2 chữ cái A-Z sau Trim + ToUpperInvariant. Rỗng = null.</summary>
    public static string? NormalizeDestinationMarket(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().ToUpperInvariant();
        if (v.Length != 2 || !IsAsciiUpper(v[0]) || !IsAsciiUpper(v[1]))
            throw new BusinessException(ArilyDomainErrorCodes.LotDestinationMarketInvalid);
        return v;
    }

    private static string? NormalizeCode(string? value, string errorCode)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().ToUpperInvariant();
        if (v.Length > MaxCodeLength)
            throw new BusinessException(errorCode);
        foreach (var c in v)
        {
            if (!(IsAsciiUpper(c) || (c >= '0' && c <= '9') || c is '-' or '.' or '/' or '_'))
                throw new BusinessException(errorCode);
        }
        return v;
    }

    private static bool IsAsciiUpper(char c) => c >= 'A' && c <= 'Z';
}
