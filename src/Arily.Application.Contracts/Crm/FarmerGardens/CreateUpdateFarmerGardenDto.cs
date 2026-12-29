using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Crm.FarmerGardens;

public class CreateUpdateFarmerGardenDto
{
    [Required]
    public Guid ProductCategoryId { get; set; }

    [Required]
    [StringLength(200)]
    public string GardenName { get; set; } = null!;

    [Range(0, 10000)]
    public decimal? AreaHectare { get; set; }

    [Range(0, 10000000)]
    public decimal? EstimatedYieldKg { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    /// <summary>
    /// GeoJSON Polygon (chỉ geometry). Server tự tính diện tích.
    /// Update: null/rỗng = GIỮ NGUYÊN ranh giới hiện có (muốn xoá phải đặt <see cref="ClearBoundary"/>).
    /// </summary>
    [StringLength(64 * 1024)]
    public string? BoundaryGeoJson { get; set; }

    /// <summary>Chỉ dùng khi Update: true = xoá ranh giới và diện tích (ưu tiên hơn BoundaryGeoJson).</summary>
    public bool ClearBoundary { get; set; }

    /// <summary>
    /// Mã vùng trồng (PUC). Server chuẩn hoá (Trim, chữ hoa), chỉ nhận A-Z 0-9 - . / _ tối đa 50 ký tự.
    /// Update: null/rỗng = GIỮ NGUYÊN (muốn xoá phải đặt <see cref="ClearGrowingAreaCode"/>).
    /// </summary>
    [StringLength(200)]
    public string? GrowingAreaCode { get; set; }

    /// <summary>Chỉ dùng khi Update: true = xoá mã vùng trồng (ưu tiên hơn GrowingAreaCode).</summary>
    public bool ClearGrowingAreaCode { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    public CommonStatus Status { get; set; } = CommonStatus.Active;
}
