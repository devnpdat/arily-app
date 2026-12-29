using System;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Crm.FarmerGardens;

public class FarmerGardenDto : FullAuditedEntityDto<Guid>
{
    public Guid FarmerId { get; set; }
    public Guid ProductCategoryId { get; set; }
    public string GardenName { get; set; } = null!;
    public decimal? AreaHectare { get; set; }
    public decimal? EstimatedYieldKg { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? BoundaryGeoJson { get; set; }
    public decimal? BoundaryAreaHectare { get; set; }
    public string? GrowingAreaCode { get; set; }

    /// <summary>Tự khai không chuyển đổi rừng sau 31/12/2020 (chỉ là tự khai, không phải kết luận của hệ thống).</summary>
    public DateTime? DeforestationFreeDeclaredAt { get; set; }
    public DeforestationDeclarationSource? DeforestationFreeDeclarationSource { get; set; }
    public string? DeforestationFreeEvidenceRef { get; set; }
    public string? Address { get; set; }
    public string? Note { get; set; }
    public CommonStatus Status { get; set; }
}
