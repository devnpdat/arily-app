using System;
using System.Globalization;
using System.Security.Cryptography;
using Arily.Privacy;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Arily.EntityFrameworkCore;

/// <summary>
/// Mã hoá toạ độ (double?) thành chuỗi khi ghi DB và giải mã khi đọc (P1-11c). Cùng khoá và thuật toán với
/// <see cref="PiiValueConverter"/>. Số được viết bằng InvariantCulture, định dạng "R" nên không mất độ chính xác.
/// null giữ null. Dữ liệu cũ chưa mã hoá (số dạng chuỗi) vẫn đọc được vì Unprotect trả nguyên văn.
/// Cột mã hoá dùng ngẫu nhiên nonce nên không so sánh khoảng/bằng được trên SQL; chỉ so sánh null.
/// </summary>
public class PiiDoubleValueConverter : ValueConverter<double?, string?>
{
    public PiiDoubleValueConverter()
        : base(
            v => ToProvider(v),
            v => FromProvider(v))
    {
    }

    public static string? ToProvider(double? value)
    {
        if (!value.HasValue)
            return null;

        return PiiProtectorAccessor.Required.Protect(value.Value.ToString("R", CultureInfo.InvariantCulture));
    }

    public static double? FromProvider(string? stored)
    {
        var plain = PiiProtectorAccessor.Required.Unprotect(stored);
        if (plain == null)
            return null;

        // Thông báo lỗi cố ý không kèm giá trị để toạ độ không lọt vào log.
        if (!double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
            throw new CryptographicException("Giá trị toạ độ trong cột không đúng định dạng số.");

        return result;
    }
}
