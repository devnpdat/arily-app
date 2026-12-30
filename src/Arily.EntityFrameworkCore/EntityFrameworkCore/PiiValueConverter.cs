using Arily.Privacy;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Arily.EntityFrameworkCore;

/// <summary>
/// Mã hoá/giải mã cột PII khi ghi/đọc DB (P1-11). Protector lấy từ <see cref="PiiProtectorAccessor"/> tại thời điểm
/// chuyển đổi giá trị (không phải lúc dựng model), nên <c>dotnet ef</c> design-time không cần khoá.
/// Dữ liệu cũ chưa mã hoá vẫn đọc được (Unprotect trả nguyên văn).
/// </summary>
public class PiiValueConverter : ValueConverter<string?, string?>
{
    public PiiValueConverter()
        : base(
            v => PiiProtectorAccessor.Required.Protect(v),
            v => PiiProtectorAccessor.Required.Unprotect(v))
    {
    }
}
