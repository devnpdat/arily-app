using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>
/// P3-06: dự báo thu hoạch. Nông dân báo "vườn sắp chín" qua link /f/{token} (hoặc nhân viên nhập hộ),
/// thương lái xem lịch theo tuần để lên kế hoạch thu mua. Ngày tính theo giờ VN.
/// </summary>
public class HarvestForecast : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int NoteMaxLength = 200;
    public const int IpHashMaxLength = 128;
    public const int MaxSpanDays = 60;
    public const int MaxPastDays = 7;
    public const int MaxFutureDays = 365;
    public const decimal MaxEstimatedKg = 1_000_000m;
    public const int MaxActivePerFarmer = 20;

    public Guid? TenantId { get; set; }

    public Guid FarmerId { get; private set; }
    public Guid? GardenId { get; private set; }
    public Guid ProductId { get; private set; }

    public DateOnly ExpectedFrom { get; private set; }
    public DateOnly ExpectedTo { get; private set; }

    /// <summary>Sản lượng ước tính (kg), null = chưa biết.</summary>
    public decimal? EstimatedKg { get; private set; }

    public HarvestForecastSource Source { get; private set; }
    public HarvestForecastStatus Status { get; private set; }
    public string? Note { get; private set; }

    /// <summary>HMAC của IP lúc nông dân báo. Không lưu IP thô.</summary>
    public string? ReportedIpHash { get; private set; }

    protected HarvestForecast() { }

    public HarvestForecast(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        Guid? gardenId,
        Guid productId,
        DateOnly expectedFrom,
        DateOnly expectedTo,
        decimal? estimatedKg,
        string? note,
        HarvestForecastSource source,
        string? reportedIpHash,
        DateOnly todayVn) : base(id)
    {
        TenantId = tenantId;
        FarmerId = farmerId;
        ProductId = productId;
        Source = source;
        Status = HarvestForecastStatus.Active;
        ReportedIpHash = reportedIpHash is { Length: > IpHashMaxLength } ? reportedIpHash[..IpHashMaxLength] : reportedIpHash;
        SetDetails(gardenId, expectedFrom, expectedTo, estimatedKg, note, todayVn);
    }

    /// <summary>Chỉ sửa được khi còn Active. Không đổi nông dân/sản phẩm (huỷ và báo lại).</summary>
    public void Update(Guid? gardenId, DateOnly expectedFrom, DateOnly expectedTo, decimal? estimatedKg, string? note, DateOnly todayVn)
    {
        if (Status != HarvestForecastStatus.Active)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastInvalidTransition);
        SetDetails(gardenId, expectedFrom, expectedTo, estimatedKg, note, todayVn);
    }

    public void Cancel()
    {
        if (Status != HarvestForecastStatus.Active)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastInvalidTransition);
        Status = HarvestForecastStatus.Cancelled;
    }

    public void MarkHarvested()
    {
        if (Status != HarvestForecastStatus.Active)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastInvalidTransition);
        Status = HarvestForecastStatus.Harvested;
    }

    /// <summary>P2-08: xoá ghi chú tự do và hash IP khi ẩn danh hoá. Giữ ngày, sản lượng, trạng thái.</summary>
    public void Scrub()
    {
        Note = null;
        ReportedIpHash = null;
    }

    private void SetDetails(Guid? gardenId, DateOnly from, DateOnly to, decimal? estimatedKg, string? note, DateOnly todayVn)
    {
        if (from > to)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastDatesInvalid);
        if (to.DayNumber - from.DayNumber > MaxSpanDays)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastSpanTooLong);
        if (from < todayVn.AddDays(-MaxPastDays) || to > todayVn.AddDays(MaxFutureDays))
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastDateOutOfRange);

        decimal? kg = null;
        if (estimatedKg.HasValue)
        {
            kg = Math.Round(estimatedKg.Value, 2, MidpointRounding.AwayFromZero);
            if (kg <= 0 || kg > MaxEstimatedKg)
                throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastKgInvalid);
        }

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note != null && note.Length > NoteMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.HarvestForecastFieldInvalid);

        GardenId = gardenId;
        ExpectedFrom = from;
        ExpectedTo = to;
        EstimatedKg = kg;
        Note = note;
    }
}
