using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.Catalog.Products;

public class CreateUpdateProductDto
{
    [Required]
    public Guid ProductCategoryId { get; set; }

    [Required]
    public Guid UnitOfMeasureId { get; set; }

    [Required]
    [StringLength(50)]
    public string Code { get; set; } = null!;

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = null!;

    [Range(0, 1)]
    public decimal DefaultLossRate { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }

    /// <summary>Mã HS, ví dụ "0901" hoặc "0901.11". Kiểm tra định dạng ở domain (Product.SetHsCode).
    /// Không đặt StringLength để input quá dài cũng nhận đúng lỗi Arily:Product:InvalidHsCode.</summary>
    public string? HsCode { get; set; }

    /// <summary>Bắt buộc phiếu kiểm nghiệm Cadmium/Auramine O khi xuất Trung Quốc (vd sầu riêng).</summary>
    public bool RequiresLabTestForChina { get; set; } = true;

    public CommonStatus Status { get; set; } = CommonStatus.Active;
}
