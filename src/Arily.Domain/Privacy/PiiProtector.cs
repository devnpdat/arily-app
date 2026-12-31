using System;
using System.Security.Cryptography;
using System.Text;
using Volo.Abp.DependencyInjection;

namespace Arily.Privacy;

/// <summary>AES-GCM 256, nonce 12 byte ngẫu nhiên cho mỗi lần mã hoá, tag 16 byte. Không log bản rõ/bản mã.</summary>
public class PiiProtector : IPiiProtector, ISingletonDependency
{
    public const string Prefix = "enc:v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly PiiKeyRing _ring;

    public PiiProtector(PiiKeyRing ring)
    {
        _ring = ring;
    }

    public string? Protect(string? plaintext)
    {
        if (plaintext == null)
            return null;

        var data = Encoding.UTF8.GetBytes(plaintext);
        var blob = new byte[NonceSize + TagSize + data.Length];
        RandomNumberGenerator.Fill(blob.AsSpan(0, NonceSize));

        using var aes = new AesGcm(_ring.CurrentEncryptionKey, TagSize);
        aes.Encrypt(
            blob.AsSpan(0, NonceSize),
            data,
            blob.AsSpan(NonceSize + TagSize),
            blob.AsSpan(NonceSize, TagSize));

        return Prefix + _ring.CurrentKeyId + ":" + Convert.ToBase64String(blob);
    }

    public string? Unprotect(string? stored)
    {
        if (stored == null)
            return null;
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
            return stored; // dữ liệu cũ chưa mã hoá

        var rest = stored.Substring(Prefix.Length);
        string keyId;
        string encoded;
        var sep = rest.IndexOf(':');
        // Protect luôn ghi kid từ bản đầu tiên (commit 846b3df), nên dạng "enc:v1:<base64>" chưa từng được phát hành.
        // Không đoán khoá: sau khi xoay khoá, đoán bằng khoá hiện tại sẽ giải mã sai mà không ai biết.
        if (sep <= 0)
            throw new CryptographicException("Dữ liệu PII đã mã hoá thiếu key id (định dạng enc:v1:<kid>:<base64>).");

        keyId = rest.Substring(0, sep);
        encoded = rest.Substring(sep + 1);

        if (!_ring.TryGetEncryptionKey(keyId, out var key))
            throw new CryptographicException("Không tìm thấy khoá giải mã PII cho key id này.");

        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            throw new CryptographicException("Dữ liệu PII đã mã hoá không đúng định dạng.");
        }

        if (blob.Length < NonceSize + TagSize)
            throw new CryptographicException("Dữ liệu PII đã mã hoá không đúng định dạng.");

        var cipherLength = blob.Length - NonceSize - TagSize;
        var plain = new byte[cipherLength];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(
            blob.AsSpan(0, NonceSize),
            blob.AsSpan(NonceSize + TagSize, cipherLength),
            blob.AsSpan(NonceSize, TagSize),
            plain);

        return Encoding.UTF8.GetString(plain);
    }

    public string? BlindIndex(string? normalizedPhone)
    {
        if (string.IsNullOrWhiteSpace(normalizedPhone))
            return null;

        var hash = HMACSHA256.HashData(_ring.IndexKey, Encoding.UTF8.GetBytes(normalizedPhone));
        return Convert.ToHexStringLower(hash);
    }
}
