namespace Arily.Privacy;

public static class PiiColumns
{
    /// <summary>
    /// Độ dài tối đa cột chứa dữ liệu đã mã hoá (SĐT, địa chỉ). Bản mã dài hơn bản rõ:
    /// 7 (tiền tố) + kid + 1 + base64(28 + số byte UTF-8). 512 ký tự đủ cho khoảng 360 byte bản rõ.
    /// </summary>
    public const int MaxLength = 512;

    /// <summary>Độ dài PhoneHash (HMAC-SHA256 hex).</summary>
    public const int HashLength = 64;
}
