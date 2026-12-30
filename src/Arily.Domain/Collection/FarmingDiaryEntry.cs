using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>
/// P3-05: nhật ký canh tác. Nông dân tự ghi qua link /f/{token} (hoặc nhân viên ghi hộ), có thể kèm ảnh/ghi âm.
/// Ngày làm việc tính theo giờ VN.
/// </summary>
public class FarmingDiaryEntry : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int NoteMaxLength = 1000;
    public const int ProductNameMaxLength = 200;
    public const int DosageMaxLength = 200;
    public const int IpHashMaxLength = 128;
    public const int MaxPastDays = 365;
    public const int MaxEntriesPerFarmerPerDay = 30;

    public Guid? TenantId { get; set; }

    public Guid FarmerId { get; private set; }
    public Guid? GardenId { get; private set; }
    public FarmingDiaryEventType EventType { get; private set; }
    public DateOnly PerformedOn { get; private set; }
    public string? Note { get; private set; }

    /// <summary>Tên thuốc/phân bón (nếu có).</summary>
    public string? InputName { get; private set; }

    /// <summary>Liều lượng (nếu có), nhập tự do.</summary>
    public string? Dosage { get; private set; }

    public FarmingDiarySource Source { get; private set; }

    /// <summary>HMAC của IP lúc ghi. Không lưu IP thô.</summary>
    public string? ReportedIpHash { get; private set; }

    protected FarmingDiaryEntry() { }

    public FarmingDiaryEntry(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        Guid? gardenId,
        FarmingDiaryEventType eventType,
        DateOnly performedOn,
        string? note,
        string? inputName,
        string? dosage,
        FarmingDiarySource source,
        string? reportedIpHash,
        DateOnly todayVn) : base(id)
    {
        if (!Enum.IsDefined(eventType) || !Enum.IsDefined(source))
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryFieldInvalid);
        if (performedOn > todayVn || performedOn < todayVn.AddDays(-MaxPastDays))
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryDateInvalid);

        TenantId = tenantId;
        FarmerId = farmerId;
        GardenId = gardenId;
        EventType = eventType;
        PerformedOn = performedOn;
        Source = source;
        Note = Clean(note, NoteMaxLength);
        InputName = Clean(inputName, ProductNameMaxLength);
        Dosage = Clean(dosage, DosageMaxLength);
        ReportedIpHash = reportedIpHash is { Length: > IpHashMaxLength } ? reportedIpHash[..IpHashMaxLength] : reportedIpHash;
    }

    /// <summary>P2-08: xoá văn bản tự do và hash IP trước khi xoá mềm bản ghi.</summary>
    public void Scrub()
    {
        Note = null;
        InputName = null;
        Dosage = null;
        ReportedIpHash = null;
    }

    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var v = value.Trim();
        if (v.Length > max)
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryFieldInvalid);
        return v;
    }
}
