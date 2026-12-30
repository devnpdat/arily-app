using System;

namespace Arily.Privacy;

/// <summary>
/// Cầu nối tĩnh để EF ValueConverter và entity (PhoneHash) dùng được <see cref="IPiiProtector"/>.
/// Được gán ở ArilyDomainModule.OnPreApplicationInitialization. ValueConverter chỉ gọi accessor lúc
/// chuyển đổi giá trị, không gọi lúc dựng model, nên <c>dotnet ef</c> (design-time) không cần khoá.
/// </summary>
public static class PiiProtectorAccessor
{
    private static volatile IPiiProtector? _current;

    public static IPiiProtector? Current => _current;

    public static void Initialize(IPiiProtector protector)
    {
        _current = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    public static IPiiProtector Required =>
        _current ?? throw new InvalidOperationException(
            "IPiiProtector chưa được khởi tạo. ArilyDomainModule phải chạy OnPreApplicationInitialization trước khi truy cập dữ liệu PII.");
}
