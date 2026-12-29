using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Scales;

/// <summary>Cân dùng để cân hàng của nông dân, kèm thông tin kiểm định.</summary>
public class Scale : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int CodeMaxLength = 32;
    public const int NameMaxLength = 128;
    public const int TextMaxLength = 64;

    /// <summary>Số ngày trước hạn kiểm định bắt đầu cảnh báo "sắp hết hạn".</summary>
    public const int ExpiringSoonDays = 30;

    /// <summary>Chênh lệch giờ Việt Nam so với UTC.</summary>
    private const int VietnamUtcOffsetHours = 7;

    public Guid? TenantId { get; set; }

    /// <summary>Mã cân, duy nhất trong tenant (không tính bản ghi đã xoá). Không đổi sau khi tạo.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>Số hiệu (serial) in trên thân cân.</summary>
    public string? SerialNumber { get; private set; }

    /// <summary>Mức cân tối đa (kg), &gt; 0.</summary>
    public decimal MaxCapacityKg { get; private set; }

    /// <summary>Độ chia (kg), &gt; 0 nếu có.</summary>
    public decimal? DivisionKg { get; private set; }

    /// <summary>Số giấy chứng nhận kiểm định.</summary>
    public string? VerificationCertificateNo { get; private set; }

    public DateOnly? VerifiedAt { get; private set; }

    public DateOnly? VerificationExpiresAt { get; private set; }

    public bool IsActive { get; private set; }

    protected Scale() { }

    public Scale(
        Guid id,
        Guid? tenantId,
        string code,
        string name,
        string? serialNumber,
        decimal maxCapacityKg,
        decimal? divisionKg,
        string? verificationCertificateNo,
        DateOnly? verifiedAt,
        DateOnly? verificationExpiresAt) : base(id)
    {
        var normalizedCode = (code ?? string.Empty).Trim();
        if (normalizedCode.Length == 0 || normalizedCode.Length > CodeMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleCodeInvalid);

        TenantId = tenantId;
        Code = normalizedCode;
        IsActive = true;
        SetDetails(name, serialNumber, maxCapacityKg, divisionKg, verificationCertificateNo, verifiedAt, verificationExpiresAt);
    }

    /// <summary>Cập nhật thông tin cân (trừ Code). Kiểm tra hết rồi mới gán, lỗi thì không đổi gì.</summary>
    public void Update(
        string name,
        string? serialNumber,
        decimal maxCapacityKg,
        decimal? divisionKg,
        string? verificationCertificateNo,
        DateOnly? verifiedAt,
        DateOnly? verificationExpiresAt)
    {
        SetDetails(name, serialNumber, maxCapacityKg, divisionKg, verificationCertificateNo, verifiedAt, verificationExpiresAt);
    }

    public void Deactivate() => IsActive = false;

    /// <summary>Tình trạng kiểm định tại ngày <paramref name="todayVn"/> (ngày theo giờ Việt Nam).</summary>
    public ScaleVerificationStatus GetVerificationStatus(DateOnly todayVn)
        => GetVerificationStatus(VerificationExpiresAt, todayVn);

    public static ScaleVerificationStatus GetVerificationStatus(DateOnly? verificationExpiresAt, DateOnly todayVn)
    {
        if (verificationExpiresAt is not { } expires)
            return ScaleVerificationStatus.Unknown;

        var daysLeft = expires.DayNumber - todayVn.DayNumber;
        if (daysLeft < 0)
            return ScaleVerificationStatus.Expired;
        if (daysLeft <= ExpiringSoonDays)
            return ScaleVerificationStatus.ExpiringSoon;
        return ScaleVerificationStatus.Valid;
    }

    /// <summary>Đổi thời điểm UTC sang ngày theo giờ Việt Nam (UTC+7).</summary>
    public static DateOnly ToVietnamDate(DateTime utcNow)
        => DateOnly.FromDateTime(utcNow.AddHours(VietnamUtcOffsetHours));

    /// <summary>Cân phải đang hoạt động và khối lượng cân không vượt mức cân tối đa.</summary>
    public void EnsureCanWeigh(decimal grossWeightKg)
    {
        if (!IsActive)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleInactive);
        if (grossWeightKg > MaxCapacityKg)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleOverCapacity);
    }

    private void SetDetails(
        string name,
        string? serialNumber,
        decimal maxCapacityKg,
        decimal? divisionKg,
        string? verificationCertificateNo,
        DateOnly? verifiedAt,
        DateOnly? verificationExpiresAt)
    {
        var normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length == 0 || normalizedName.Length > NameMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleNameInvalid);

        var serial = NullIfBlank(serialNumber);
        var certificateNo = NullIfBlank(verificationCertificateNo);
        if (serial?.Length > TextMaxLength || certificateNo?.Length > TextMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleTextTooLong);

        if (maxCapacityKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleCapacityMustBePositive);
        if (divisionKg.HasValue && divisionKg.Value <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleDivisionMustBePositive);

        if (verifiedAt.HasValue && verificationExpiresAt.HasValue && verificationExpiresAt.Value < verifiedAt.Value)
            throw new BusinessException(ArilyDomainErrorCodes.ScaleVerificationDatesInvalid);

        Name = normalizedName;
        SerialNumber = serial;
        MaxCapacityKg = maxCapacityKg;
        DivisionKg = divisionKg;
        VerificationCertificateNo = certificateNo;
        VerifiedAt = verifiedAt;
        VerificationExpiresAt = verificationExpiresAt;
    }

    private static string? NullIfBlank(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
