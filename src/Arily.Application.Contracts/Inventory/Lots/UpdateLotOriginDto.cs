using System;
using System.ComponentModel.DataAnnotations;

namespace Arily.Inventory.Lots;

/// <summary>
/// Sửa hồ sơ xuất khẩu của lô. Trường null = GIỮ NGUYÊN; muốn xoá phải đặt cờ Clear tương ứng (ưu tiên hơn giá trị).
/// Server chuẩn hoá mã (Trim, chữ hoa). Mã sai ký tự/độ dài hoặc thị trường không phải 2 chữ cái thì báo lỗi nghiệp vụ.
/// </summary>
public class UpdateLotOriginDto
{
    [StringLength(200)]
    public string? GrowingAreaCode { get; set; }
    public bool ClearGrowingAreaCode { get; set; }

    [StringLength(200)]
    public string? PackingHouseCode { get; set; }
    public bool ClearPackingHouseCode { get; set; }

    public DateOnly? HarvestDate { get; set; }
    public bool ClearHarvestDate { get; set; }

    [StringLength(20)]
    public string? DestinationMarket { get; set; }
    public bool ClearDestinationMarket { get; set; }
}
