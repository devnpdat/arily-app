namespace Arily.Enums;

/// <summary>P3-06: ai báo dự báo thu hoạch.</summary>
public enum HarvestForecastSource
{
    Portal = 0,
    Staff = 1
}

/// <summary>P3-06: trạng thái dự báo thu hoạch.</summary>
public enum HarvestForecastStatus
{
    Active = 0,
    Harvested = 1,
    Cancelled = 2
}
