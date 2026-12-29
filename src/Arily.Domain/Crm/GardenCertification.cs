using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Crm;

/// <summary>Chứng nhận của vườn (VietGAP, GlobalGAP, ...). Duy nhất theo (tenant, vườn, loại, số) trong số bản ghi chưa xoá.</summary>
public class GardenCertification : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxCertificateNoLength = 64;
    public const int MaxIssuedByLength = 256;

    public Guid? TenantId { get; set; }
    public Guid FarmerGardenId { get; private set; }
    public CertificationType Type { get; private set; }
    public string CertificateNo { get; private set; } = null!;
    public string? IssuedBy { get; private set; }
    public DateOnly? IssuedDate { get; private set; }
    public DateOnly ExpiryDate { get; private set; }

    protected GardenCertification() { }

    public GardenCertification(
        Guid id, Guid? tenantId, Guid farmerGardenId, CertificationType type,
        string certificateNo, string? issuedBy, DateOnly? issuedDate, DateOnly expiryDate) : base(id)
    {
        TenantId = tenantId;
        FarmerGardenId = farmerGardenId;
        Update(type, certificateNo, issuedBy, issuedDate, expiryDate);
    }

    /// <summary>Đặt lại toàn bộ thông tin chứng nhận (không đổi vườn). Kiểm tra xong mới gán nên lỗi không để bản ghi nửa vời.</summary>
    public void Update(CertificationType type, string certificateNo, string? issuedBy, DateOnly? issuedDate, DateOnly expiryDate)
    {
        if (!Enum.IsDefined(type))
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationTypeInvalid);

        var no = certificateNo?.Trim();
        if (string.IsNullOrEmpty(no) || no.Length > MaxCertificateNoLength)
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationNumberInvalid);

        var by = string.IsNullOrWhiteSpace(issuedBy) ? null : issuedBy.Trim();
        if (by != null && by.Length > MaxIssuedByLength)
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationIssuedByTooLong);

        if (expiryDate == default || (issuedDate.HasValue && expiryDate <= issuedDate.Value))
            throw new BusinessException(ArilyDomainErrorCodes.GardenCertificationDatesInvalid);

        Type = type;
        CertificateNo = no;
        IssuedBy = by;
        IssuedDate = issuedDate;
        ExpiryDate = expiryDate;
    }
}
