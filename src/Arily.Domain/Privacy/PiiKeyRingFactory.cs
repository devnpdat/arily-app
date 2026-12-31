using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;

namespace Arily.Privacy;

/// <summary>
/// Nạp khoá PII. Thứ tự: biến môi trường, rồi file ở cấu hình <c>App:Pii:KeyFile</c> (chỉ đường dẫn nằm trong appsettings;
/// file có các dòng <c>TÊN=giá_trị</c>, bỏ qua dòng trống và dòng bắt đầu bằng #).
/// Thiếu khoá: Development/Test sinh khoá tạm (cố định trong tiến trình, KHÔNG sống qua lần chạy sau) và cảnh báo;
/// môi trường khác ném lỗi khi khởi động.
/// <para>
/// Xoay khoá mã hoá: đặt khoá mới vào <see cref="EncKeyVar"/> với <see cref="KeyIdVar"/> mới, và đưa khoá cũ vào
/// <see cref="RetiredKeysVar"/> dạng <c>kid1:base64,kid2:base64</c>. Khoá cũ chỉ dùng để GIẢI MÃ; mã hoá luôn dùng khoá hiện tại.
/// Dữ liệu cũ vẫn mang kid cũ cho tới khi được mã hoá lại bằng <see cref="PiiReEncryptionService"/>
/// (DbMigrator <c>--reencrypt-pii</c>, xem docs/ops/pii-keys.md).
/// </para>
/// <para>
/// CHƯA hỗ trợ xoay khoá blind index (<see cref="IndexKeyVar"/>): đổi khoá này làm mọi blind index đã lưu sai,
/// cần tính lại toàn bộ index trước. Không đổi <see cref="IndexKeyVar"/> khi xoay khoá mã hoá.
/// </para>
/// </summary>
public static class PiiKeyRingFactory
{
    public const string EncKeyVar = "ARILY_PII_ENC_KEY";
    public const string IndexKeyVar = "ARILY_PII_INDEX_KEY";
    public const string KeyIdVar = "ARILY_PII_ENC_KEY_ID";
    public const string RetiredKeysVar = "ARILY_PII_ENC_KEYS_RETIRED";
    public const string KeyFileConfig = "App:Pii:KeyFile";

    // Một khoá tạm cho cả tiến trình, để nhiều host ABP trong cùng tiến trình (test) dùng chung và đọc được dữ liệu của nhau.
    private static readonly Lazy<byte[]> EphemeralEnc = new(() => RandomNumberGenerator.GetBytes(PiiKeyRing.KeySize));
    private static readonly Lazy<byte[]> EphemeralIndex = new(() => RandomNumberGenerator.GetBytes(PiiKeyRing.KeySize));

    public static PiiKeyRing Create(
        IConfiguration configuration,
        IAbpHostEnvironment environment,
        ILogger logger,
        Func<string, string?>? getEnvironmentVariable = null)
    {
        getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
        var allowEphemeral = environment.IsDevelopment() || environment.IsEnvironment("Test");
        var fileValues = ReadKeyFile(configuration[KeyFileConfig]);

        string? Lookup(string name)
        {
            var value = getEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
                fileValues.TryGetValue(name, out value);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        var keyId = Lookup(KeyIdVar) ?? PiiKeyRing.DefaultKeyId;
        var encValue = Lookup(EncKeyVar);
        var indexValue = Lookup(IndexKeyVar);

        var missing = new List<string>();
        if (encValue == null) missing.Add(EncKeyVar);
        if (indexValue == null) missing.Add(IndexKeyVar);

        if (missing.Count > 0 && !allowEphemeral)
        {
            throw new InvalidOperationException(
                $"Thiếu khoá PII: {string.Join(", ", missing)}. Đặt biến môi trường (base64 của 32 byte) " +
                $"hoặc trỏ {KeyFileConfig} tới file chứa khoá. Ngoài Development/Test không được dùng khoá tạm.");
        }

        if (missing.Count > 0)
        {
            logger.LogWarning(
                "Thiếu {Variables}: dùng khoá PII TẠM của tiến trình này. Dữ liệu mã hoá bằng khoá tạm sẽ không giải mã được sau khi khởi động lại.",
                string.Join(", ", missing));
        }

        var enc = encValue != null ? DecodeKey(EncKeyVar, encValue) : EphemeralEnc.Value;
        var index = indexValue != null ? DecodeKey(IndexKeyVar, indexValue) : EphemeralIndex.Value;

        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [keyId] = enc };
        foreach (var (retiredId, retiredKey) in ParseRetiredKeys(Lookup(RetiredKeysVar), keyId))
            keys[retiredId] = retiredKey;

        return new PiiKeyRing(keyId, keys, index);
    }

    // Thông báo lỗi chỉ nêu tên biến, kid hoặc số thứ tự mục; không bao giờ chứa giá trị khoá.
    private static List<(string KeyId, byte[] Key)> ParseRetiredKeys(string? raw, string currentKeyId)
    {
        var result = new List<(string, byte[])>();
        if (raw == null)
            return result;

        var compact = string.Concat(raw.Where(c => !char.IsWhiteSpace(c)));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        foreach (var entry in compact.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            position++;
            var colon = entry.IndexOf(':');
            if (colon < 0)
                throw new InvalidOperationException(
                    $"{RetiredKeysVar}: mục thứ {position} không đúng định dạng kid:base64.");

            var kid = entry.Substring(0, colon);
            var base64 = entry.Substring(colon + 1);

            if (!PiiKeyRing.IsValidKeyId(kid))
                throw new InvalidOperationException(
                    $"{RetiredKeysVar}: key id ở mục thứ {position} sai pattern (chữ, số, '_' hoặc '-', tối đa 16 ký tự).");
            if (kid == currentKeyId)
                throw new InvalidOperationException(
                    $"{RetiredKeysVar}: kid '{kid}' trùng với kid hiện tại ({KeyIdVar}).");
            if (!seen.Add(kid))
                throw new InvalidOperationException($"{RetiredKeysVar}: kid '{kid}' bị lặp lại.");

            result.Add((kid, DecodeKey($"{RetiredKeysVar} (kid '{kid}')", base64)));
        }

        return result;
    }

    private static byte[] DecodeKey(string name, string base64)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{name} không phải base64 hợp lệ.");
        }

        if (bytes.Length != PiiKeyRing.KeySize)
            throw new InvalidOperationException($"{name} phải là base64 của đúng {PiiKeyRing.KeySize} byte.");
        return bytes;
    }

    private static Dictionary<string, string> ReadKeyFile(string? path)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(path))
            return result;

        if (!File.Exists(path))
            throw new InvalidOperationException($"Không tìm thấy file khoá PII ở đường dẫn cấu hình {KeyFileConfig}.");

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            var name = line.Substring(0, eq).Trim();
            var value = line.Substring(eq + 1).Trim().Trim('"', '\'');
            result[name] = value;
        }

        return result;
    }
}
