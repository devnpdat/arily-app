using System;
using Arily.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.FarmerLinks;

/// <summary>Nhật ký mỗi lần mở link (chỉ thêm). Không lưu IP gốc, chỉ HMAC của IP.</summary>
public class FarmerLinkAccessLog : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int IpHashMaxLength = 64;
    public const int UserAgentMaxLength = 80;

    public Guid? TenantId { get; private set; }
    /// <summary>Null khi không tìm thấy link (NotFound, RateLimited trước khi tra).</summary>
    public Guid? LinkId { get; private set; }
    public FarmerLinkAccessResult Result { get; private set; }
    public string? IpHash { get; private set; }
    public string? UserAgent { get; private set; }

    protected FarmerLinkAccessLog()
    {
    }

    private FarmerLinkAccessLog(Guid id) : base(id)
    {
    }

    public static FarmerLinkAccessLog Create(
        Guid id,
        Guid? tenantId,
        Guid? linkId,
        FarmerLinkAccessResult result,
        string? ipHash,
        string? userAgent)
    {
        var ua = userAgent?.Trim();
        if (ua != null && ua.Length > UserAgentMaxLength)
            ua = ua[..UserAgentMaxLength];

        return new FarmerLinkAccessLog(id)
        {
            TenantId = tenantId,
            LinkId = linkId,
            Result = result,
            IpHash = ipHash,
            UserAgent = ua
        };
    }

    /// <summary>Xoá dữ liệu nhận dạng (HMAC của IP, user agent). Giữ thời điểm, kết quả và LinkId để kiểm toán.</summary>
    public void Scrub()
    {
        IpHash = null;
        UserAgent = null;
    }
}
