namespace Arily.Privacy;

/// <summary>
/// Mã hoá/giải mã trường PII (SĐT, địa chỉ) và tạo blind index để tìm chính xác theo SĐT (P1-11).
/// </summary>
public interface IPiiProtector
{
    /// <summary>Mã hoá AES-GCM. null → null. Kết quả dạng <c>enc:v1:&lt;kid&gt;:base64(nonce12|tag16|ciphertext)</c>.</summary>
    string? Protect(string? plaintext);

    /// <summary>
    /// Giải mã. Chuỗi không có tiền tố <c>enc:v1:</c> (dữ liệu cũ) được trả nguyên văn.
    /// Chuỗi có tiền tố nhưng bị sửa/sai khoá thì ném <see cref="System.Security.Cryptography.CryptographicException"/>.
    /// </summary>
    string? Unprotect(string? stored);

    /// <summary>HMAC-SHA256 (khoá riêng) của SĐT đã chuẩn hoá, hex chữ thường 64 ký tự. Rỗng/null → null.</summary>
    string? BlindIndex(string? normalizedPhone);
}
