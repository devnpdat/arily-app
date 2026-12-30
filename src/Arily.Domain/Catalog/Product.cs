using System;
using System.Linq;
using System.Text.RegularExpressions;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Catalog;

public class Product : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxHsCodeLength = 10;
    public const int MinHsCodeDigits = 4;

    private static readonly Regex HsCodePattern = new(@"^[0-9]+(\.[0-9]+)*$", RegexOptions.Compiled);

    public Guid? TenantId { get; set; }
    public Guid ProductCategoryId { get; set; }
    public Guid UnitOfMeasureId { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;

    /// <summary>Tỷ lệ hao hụt mặc định (0.00-1.00)</summary>
    public decimal DefaultLossRate { get; set; }

    public string? Note { get; set; }
    public CommonStatus Status { get; set; }

    /// <summary>Mã HS (Harmonized System) dùng khi xuất hồ sơ EUDR, ví dụ "0901" hoặc "0901.11". Null nếu chưa khai.</summary>
    public string? HsCode { get; private set; }

    /// <summary>Sản phẩm bắt buộc có phiếu kiểm nghiệm Cadmium/Auramine O khi xuất sang Trung Quốc (vd sầu riêng). Mặc định true (giữ hành vi cũ), tắt tường minh cho sản phẩm không cần.</summary>
    public bool RequiresLabTestForChina { get; set; } = true;

    protected Product() { }

    public Product(Guid id, Guid? tenantId, Guid productCategoryId, Guid unitOfMeasureId, string code, string name) : base(id)
    {
        TenantId = tenantId;
        ProductCategoryId = productCategoryId;
        UnitOfMeasureId = unitOfMeasureId;
        Code = code;
        Name = name;
        DefaultLossRate = 0;
        Status = CommonStatus.Active;
    }

    /// <summary>Kiểm tra rồi mới gán; sai định dạng thì ném BusinessException và giữ nguyên giá trị cũ.</summary>
    public void SetHsCode(string? hsCode)
    {
        HsCode = NormalizeHsCode(hsCode);
    }

    /// <summary>
    /// Null/rỗng/chỉ khoảng trắng → null. Có giá trị: bỏ mọi khoảng trắng, chỉ nhận chữ số 0-9 và dấu chấm
    /// (dấu chấm nằm giữa các nhóm số), tối thiểu <see cref="MinHsCodeDigits"/> chữ số, tối đa
    /// <see cref="MaxHsCodeLength"/> ký tự (tính cả dấu chấm). Giữ nguyên dấu chấm người dùng nhập.
    /// </summary>
    public static string? NormalizeHsCode(string? hsCode)
    {
        if (string.IsNullOrWhiteSpace(hsCode)) return null;

        var value = Regex.Replace(hsCode, @"\s+", "");
        if (value.Length > MaxHsCodeLength
            || !HsCodePattern.IsMatch(value)
            || value.Count(c => c != '.') < MinHsCodeDigits)
            throw new BusinessException(ArilyDomainErrorCodes.ProductInvalidHsCode);

        return value;
    }
}
