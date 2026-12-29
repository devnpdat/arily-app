using System;

namespace Arily.Crm.FarmerGardens;

/// <summary>Vườn còn thiếu toạ độ/ranh giới. Không chứa số điện thoại hay địa chỉ.</summary>
public class MissingLocationGardenDto
{
    public Guid GardenId { get; set; }
    public string GardenName { get; set; } = null!;
    public Guid FarmerId { get; set; }
    public string FarmerCode { get; set; } = null!;
    public string FarmerName { get; set; } = null!;
    public Guid ProductCategoryId { get; set; }

    /// <summary>Đã có đủ Latitude và Longitude.</summary>
    public bool HasPoint { get; set; }

    /// <summary>Đã có ranh giới polygon.</summary>
    public bool HasBoundary { get; set; }
}
