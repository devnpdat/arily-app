using System;
using System.Collections.Generic;
using System.IO;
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
/// </summary>
public static class PiiKeyRingFactory
{
    public const string EncKeyVar = "ARILY_PII_ENC_KEY";
    public const string IndexKeyVar = "ARILY_PII_INDEX_KEY";
    public const string KeyIdVar = "ARILY_PII_ENC_KEY_ID";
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

        return new PiiKeyRing(keyId, new Dictionary<string, byte[]> { [keyId] = enc }, index);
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
