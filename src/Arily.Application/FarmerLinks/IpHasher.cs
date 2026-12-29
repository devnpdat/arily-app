using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Arily.FarmerLinks;

/// <summary>HMAC-SHA256 của IP, để nhật ký không giữ IP gốc. Key: Arily:Pii:HmacKey.</summary>
public class IpHasher : ISingletonDependency
{
    private const string DevKey = "arily-dev-only-hmac-key-do-not-use-in-prod";

    private readonly byte[] _key;

    public IpHasher(IConfiguration configuration, ILogger<IpHasher> logger, IAbpHostEnvironment environment)
    {
        var configured = configuration["Arily:Pii:HmacKey"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            // Fail fast: môi trường thật mà thiếu key thì IpHash đoán được (key dev nằm trong mã nguồn).
            if (!environment.IsDevelopment() && !environment.IsEnvironment("Test"))
                throw new InvalidOperationException(
                    "Thiếu cấu hình Arily:Pii:HmacKey. Bắt buộc đặt khoá HMAC khi chạy ngoài môi trường Development/Test.");

            logger.LogWarning("Arily:Pii:HmacKey is not configured; using the fixed development key for IP hashing.");
            configured = DevKey;
        }
        _key = Encoding.UTF8.GetBytes(configured);
    }

    public string? Hash(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip))
            return null;
        return Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(ip.Trim()))).ToLowerInvariant();
    }
}
