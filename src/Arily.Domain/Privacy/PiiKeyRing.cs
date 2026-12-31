using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Arily.Privacy;

/// <summary>
/// Bộ khoá PII: nhiều khoá mã hoá theo key id (để xoay khoá: bản mã mới dùng <see cref="CurrentKeyId"/>,
/// bản mã cũ vẫn giải được bằng khoá cũ còn trong ring) và một khoá riêng cho blind index.
/// Đối tượng giữ khoá trong bộ nhớ, không có phương thức nào ghi/log khoá.
/// </summary>
public sealed class PiiKeyRing
{
    public const int KeySize = 32;
    public const string DefaultKeyId = "k1";

    private static readonly Regex KeyIdPattern = new("^[A-Za-z0-9_-]{1,16}$", RegexOptions.Compiled);

    private readonly Dictionary<string, byte[]> _encryptionKeys;
    private readonly byte[] _indexKey;

    public string CurrentKeyId { get; }

    public PiiKeyRing(string currentKeyId, IReadOnlyDictionary<string, byte[]> encryptionKeys, byte[] indexKey)
    {
        if (!KeyIdPattern.IsMatch(currentKeyId ?? string.Empty))
            throw new ArgumentException("Key id chỉ gồm chữ, số, '_' hoặc '-', tối đa 16 ký tự.", nameof(currentKeyId));
        if (encryptionKeys == null || !encryptionKeys.ContainsKey(currentKeyId))
            throw new ArgumentException("Ring phải chứa khoá của CurrentKeyId.", nameof(encryptionKeys));
        if (indexKey == null || indexKey.Length != KeySize)
            throw new ArgumentException($"Khoá blind index phải đúng {KeySize} byte.", nameof(indexKey));

        _encryptionKeys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (kid, key) in encryptionKeys)
        {
            if (!KeyIdPattern.IsMatch(kid))
                throw new ArgumentException("Key id không hợp lệ.", nameof(encryptionKeys));
            if (key == null || key.Length != KeySize)
                throw new ArgumentException($"Khoá mã hoá phải đúng {KeySize} byte.", nameof(encryptionKeys));
            _encryptionKeys[kid] = (byte[])key.Clone();
        }

        CurrentKeyId = currentKeyId;
        _indexKey = (byte[])indexKey.Clone();
    }

    internal static bool IsValidKeyId(string? keyId) => keyId != null && KeyIdPattern.IsMatch(keyId);

    internal byte[] CurrentEncryptionKey => _encryptionKeys[CurrentKeyId];

    internal byte[] IndexKey => _indexKey;

    internal bool TryGetEncryptionKey(string keyId, out byte[] key) => _encryptionKeys.TryGetValue(keyId, out key!);
}
