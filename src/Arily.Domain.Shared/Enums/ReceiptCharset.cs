namespace Arily.Enums;

/// <summary>Bộ chữ khi đẩy phiếu cân ra máy in nhiệt.</summary>
public enum ReceiptCharset
{
    /// <summary>UTF-8, cho máy in hỗ trợ tiếng Việt có dấu.</summary>
    Unicode = 0,

    /// <summary>Bỏ dấu tiếng Việt (đ → d), cho máy in chỉ có codepage ASCII.</summary>
    NoDiacritics = 1
}
