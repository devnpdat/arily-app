using System;
using System.Collections.Generic;
using System.Linq;

namespace Arily.Finance.VietQr;

public sealed record VietQrBank(string Bin, string ShortName, string Name);

/// <summary>
/// Danh mục BIN ngân hàng VN phổ biến (mã định danh NAPAS). Cần đối chiếu danh mục chính thức của NAPAS/NHNN trước khi phát hành.
/// </summary>
public static class VietQrBankCatalog
{
    public static readonly IReadOnlyList<VietQrBank> All = new List<VietQrBank>
    {
        new("970436", "Vietcombank", "Ngân hàng TMCP Ngoại thương Việt Nam"),
        new("970415", "VietinBank", "Ngân hàng TMCP Công thương Việt Nam"),
        new("970418", "BIDV", "Ngân hàng TMCP Đầu tư và Phát triển Việt Nam"),
        new("970405", "Agribank", "Ngân hàng Nông nghiệp và Phát triển Nông thôn Việt Nam"),
        new("970407", "Techcombank", "Ngân hàng TMCP Kỹ thương Việt Nam"),
        new("970422", "MB", "Ngân hàng TMCP Quân đội"),
        new("970416", "ACB", "Ngân hàng TMCP Á Châu"),
        new("970432", "VPBank", "Ngân hàng TMCP Việt Nam Thịnh Vượng"),
        new("970403", "Sacombank", "Ngân hàng TMCP Sài Gòn Thương Tín"),
        new("970423", "TPBank", "Ngân hàng TMCP Tiên Phong"),
    };

    public static VietQrBank? Find(string? bin) =>
        string.IsNullOrEmpty(bin) ? null : All.FirstOrDefault(x => string.Equals(x.Bin, bin, StringComparison.Ordinal));

    public static bool IsKnown(string? bin) => Find(bin) != null;
}
