using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Crm.FarmerGardens;

public class GardenCertificationDto : FullAuditedEntityDto<Guid>
{
    public Guid FarmerGardenId { get; set; }
    public CertificationType Type { get; set; }
    public string CertificateNo { get; set; } = null!;
    public string? IssuedBy { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public DateOnly ExpiryDate { get; set; }
}

/// <summary>Kiểm tra chi tiết (rỗng, độ dài, ngày) nằm ở domain để trả mã lỗi nghiệp vụ.</summary>
public class CreateUpdateGardenCertificationDto
{
    public CertificationType Type { get; set; }

    [StringLength(200)]
    public string CertificateNo { get; set; } = null!;

    [StringLength(1000)]
    public string? IssuedBy { get; set; }

    public DateOnly? IssuedDate { get; set; }

    public DateOnly ExpiryDate { get; set; }
}

/// <summary>Chứng nhận sắp/đã hết hạn. Cố ý không có SĐT, địa chỉ hay thông tin nông dân.</summary>
public class ExpiringGardenCertificationDto
{
    public Guid CertificationId { get; set; }
    public Guid FarmerGardenId { get; set; }
    public string GardenName { get; set; } = null!;
    public string? GrowingAreaCode { get; set; }
    public CertificationType Type { get; set; }
    public string CertificateNo { get; set; } = null!;
    public DateOnly ExpiryDate { get; set; }

    /// <summary>Số ngày còn lại tính từ hôm nay (giờ VN); âm nếu đã hết hạn.</summary>
    public int DaysRemaining { get; set; }
}

public class GetFarmerGardensInput : PagedAndSortedResultRequestDto
{
    /// <summary>Chỉ vườn có chứng nhận loại này còn hạn hôm nay (giờ VN).</summary>
    public CertificationType? CertificationType { get; set; }

    /// <summary>true: có mã vùng trồng; false: chưa có.</summary>
    public bool? HasGrowingAreaCode { get; set; }
}
