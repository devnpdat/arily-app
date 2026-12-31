namespace Arily.Privacy;

public static class PiiColumns
{
    /// <summary>
    /// Độ dài tối đa cột chứa dữ liệu ngắn đã mã hoá (SĐT, toạ độ). Bản mã dài hơn bản rõ:
    /// 7 (tiền tố) + kid + 1 + base64(28 + số byte UTF-8). 512 ký tự đủ cho khoảng 360 byte bản rõ.
    /// Không dùng cho cột có thể dài hơn (địa chỉ): xem <see cref="LongTextColumnType"/>.
    /// </summary>
    public const int MaxLength = 512;

    /// <summary>
    /// Kiểu cột cho bản mã của chuỗi dài (địa chỉ 500 ký tự tiếng Việt có dấu ≈ 1500-2000 byte, bản mã ≈ 2700 ký tự).
    /// </summary>
    public const string LongTextColumnType = "text";

    /// <summary>Độ dài PhoneHash (HMAC-SHA256 hex).</summary>
    public const int HashLength = 64;
}
