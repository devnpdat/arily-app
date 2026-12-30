using System;
using System.Security.Cryptography;
using System.Text;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Arily.Finance;

/// <summary>
/// P3-07: ký bản sao sổ giao dịch bằng HMAC-SHA256. Khoá lấy từ biến môi trường ARILY_STATEMENT_SIGNING_KEY (không để trong appsettings).
/// Thiếu khoá: Development/Test tự sinh khoá tạm trong bộ nhớ (mất khi khởi động lại), môi trường khác ném lỗi khi cần ký/kiểm.
/// Không ghi khoá, chữ ký hay dữ liệu ra log.
/// </summary>
public class CreditStatementSigner : ISingletonDependency
{
    public const string EnvVar = "ARILY_STATEMENT_SIGNING_KEY";

    /// <summary>Mã xác minh = 10 ký tự đầu của chữ ký (base32).</summary>
    public const int CodeLength = 10;

    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private readonly IAbpHostEnvironment _environment;
    private readonly object _lock = new();
    private byte[]? _key;

    public CreditStatementSigner(IAbpHostEnvironment environment)
    {
        _environment = environment;
    }

    /// <summary>Đọc khoá từ môi trường. Cho phép lớp con (test) thay thế.</summary>
    protected virtual string? ReadConfiguredKey() => Environment.GetEnvironmentVariable(EnvVar);

    private byte[] GetKey()
    {
        if (_key != null)
            return _key;

        lock (_lock)
        {
            if (_key != null)
                return _key;

            var configured = ReadConfiguredKey();
            if (!string.IsNullOrWhiteSpace(configured))
            {
                _key = Encoding.UTF8.GetBytes(configured);
            }
            else if (_environment.IsDevelopment() || _environment.IsEnvironment("Test"))
            {
                _key = RandomNumberGenerator.GetBytes(32);
            }
            else
            {
                throw new BusinessException(ArilyDomainErrorCodes.CreditStatementSigningKeyMissing);
            }
            return _key;
        }
    }

    /// <summary>SHA-256 (hex thường) của dữ liệu đã chuẩn hoá.</summary>
    public static string Hash(string payload)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

    /// <summary>HMAC-SHA256 của dữ liệu, mã hoá base32 (52 ký tự, không padding).</summary>
    public string Sign(string payload)
        => ToBase32(HMACSHA256.HashData(GetKey(), Encoding.UTF8.GetBytes(payload)));

    public static string CodeOf(string signature)
        => signature.Length <= CodeLength ? signature : signature[..CodeLength];

    /// <summary>So sánh mã người dùng nhập với mã của chữ ký bằng so sánh thời gian cố định (không phân biệt hoa thường, bỏ khoảng trắng/gạch ngang).</summary>
    public static bool IsCodeValid(string signature, string? code)
    {
        var normalized = (code ?? string.Empty).Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();
        var expected = Encoding.UTF8.GetBytes(CodeOf(signature));
        var actual = Encoding.UTF8.GetBytes(normalized);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public static string ToBase32(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0)
            sb.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>8 ký tự base32 ngẫu nhiên cho số tham chiếu.</summary>
    public static string RandomSuffix() => ToBase32(RandomNumberGenerator.GetBytes(5));
}
