using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.HarvestForecasts;

public class HarvestForecastDto : FullAuditedEntityDto<Guid>
{
    public Guid FarmerId { get; set; }
    public Guid? GardenId { get; set; }
    public Guid ProductId { get; set; }
    public DateOnly ExpectedFrom { get; set; }
    public DateOnly ExpectedTo { get; set; }
    public decimal? EstimatedKg { get; set; }
    public HarvestForecastSource Source { get; set; }
    public HarvestForecastStatus Status { get; set; }
    public string? Note { get; set; }
}

public class GetHarvestForecastListInput : PagedAndSortedResultRequestDto
{
    /// <summary>Lọc các dự báo có khoảng thu hoạch giao với [From, To].</summary>
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? ProductId { get; set; }
    public HarvestForecastStatus? Status { get; set; }
    public Guid? FarmerId { get; set; }
}

public class CreateHarvestForecastDto
{
    [Required]
    public Guid FarmerId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    public Guid? GardenId { get; set; }

    public DateOnly ExpectedFrom { get; set; }

    public DateOnly ExpectedTo { get; set; }

    public decimal? EstimatedKg { get; set; }

    // 200 = HarvestForecast.NoteMaxLength (Arily.Domain). Contracts không tham chiếu Domain nên không dùng hằng số; đổi một nơi thì sửa cả hai.
    [StringLength(200)]
    public string? Note { get; set; }
}

public class UpdateHarvestForecastDto
{
    public Guid? GardenId { get; set; }

    public DateOnly ExpectedFrom { get; set; }

    public DateOnly ExpectedTo { get; set; }

    public decimal? EstimatedKg { get; set; }

    // 200 = HarvestForecast.NoteMaxLength (Arily.Domain). Contracts không tham chiếu Domain nên không dùng hằng số; đổi một nơi thì sửa cả hai.
    [StringLength(200)]
    public string? Note { get; set; }
}

public class GetHarvestCalendarInput
{
    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    public Guid? ProductId { get; set; }

    /// <summary>Lọc theo mã tỉnh của nông dân (Farmer.ProvinceCode).</summary>
    public string? ProvinceCode { get; set; }
}

/// <summary>Một dòng lịch: tuần (bắt đầu thứ Hai của ExpectedFrom) x sản phẩm. Không có tên/SĐT nông dân.</summary>
public class HarvestCalendarRowDto
{
    public DateOnly WeekStart { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = null!;

    /// <summary>Mã tỉnh của nông dân (Farmer.ProvinceCode); null nếu nông dân chưa có.</summary>
    public string? RegionCode { get; set; }
    public int ForecastCount { get; set; }
    public int FarmerCount { get; set; }

    /// <summary>Tổng sản lượng ước tính; chỉ cộng các dự báo có khai kg.</summary>
    public decimal TotalEstimatedKg { get; set; }
}

public class HarvestCalendarDto
{
    public List<HarvestCalendarRowDto> Rows { get; set; } = new();
}
