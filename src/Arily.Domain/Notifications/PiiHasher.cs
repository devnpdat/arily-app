using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

/// <summary>Băm một chiều dữ liệu cá nhân (SĐT) để tra cứu/log mà không lưu bản rõ.</summary>
public interface IPiiHasher
{
    /// <summary>HMAC-SHA256, trả hex chữ thường (64 ký tự).</summary>
    string Hash(string value);
}

public class PiiHasher : IPiiHasher, ITransientDependency
{
    public const string ConfigKey = "Arily:Pii:HmacKey";
    private const string DevKey = "arily-dev-only-pii-hmac-key-change-me";
    private static int _warned;

    private readonly byte[] _key;

    public PiiHasher(IConfiguration configuration, ILogger<PiiHasher> logger, IAbpHostEnvironment environment)
    {
        var key = configuration[ConfigKey];
        if (string.IsNullOrWhiteSpace(key))
        {
            // Khoá dev nằm trong mã nguồn: ngoài Development/Test dùng nó thì hash SĐT dò ngược được.
            if (!environment.IsDevelopment() && !environment.IsEnvironment("Test"))
                throw new InvalidOperationException(
                    $"Thiếu cấu hình {ConfigKey}. Bắt buộc đặt khoá HMAC khi chạy ngoài môi trường Development/Test.");

            key = DevKey;
            if (System.Threading.Interlocked.Exchange(ref _warned, 1) == 0)
                logger.LogWarning("Thiếu cấu hình {Key}: đang dùng khoá dev, KHÔNG dùng cho production.", ConfigKey);
        }
        _key = Encoding.UTF8.GetBytes(key);
    }

    public string Hash(string value)
    {
        var bytes = HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
