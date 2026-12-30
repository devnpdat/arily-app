using System;

namespace Arily.Redis;

public static class RedisTtl
{
    /// <summary>Master data (danh mục, nông dân, khách hàng, kho) — ít thay đổi</summary>
    public static readonly TimeSpan MasterData = TimeSpan.FromHours(24);

    /// <summary>DTO chứa dữ liệu cá nhân (nông dân, khách hàng, vườn) — TTL ngắn để giảm thời gian PII nằm trong Redis (P1-11).</summary>
    public static readonly TimeSpan PersonalData = TimeSpan.FromMinutes(10);

    /// <summary>Kết quả HasConsent (P1-09 §5.3): tối đa 60 giây.</summary>
    public static readonly TimeSpan Consent = TimeSpan.FromSeconds(60);
}
