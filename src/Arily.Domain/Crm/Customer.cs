using System;
using Arily.Enums;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Crm;

public class Customer : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public string Code { get; set; } = null!;
    public string FullName { get; set; } = null!;
    private string? _phoneNumber;

    /// <summary>SĐT (mã hoá khi lưu DB). Gán giá trị sẽ tự cập nhật <see cref="PhoneHash"/>.</summary>
    // [DisableAuditing]: entity history ghi bản rõ (trước ValueConverter), xem W-18 #4c.
    [DisableAuditing]
    public string? PhoneNumber
    {
        get => _phoneNumber;
        set
        {
            _phoneNumber = value;
            PhoneHash = Arily.Privacy.PiiPhone.ComputeHash(value);
        }
    }

    /// <summary>Blind index (HMAC-SHA256 hex) của SĐT đã chuẩn hoá.</summary>
    public string? PhoneHash { get; set; }

    public string? Email { get; set; }

    /// <summary>Loại khách: Vựa, Chợ đầu mối, Siêu thị, Doanh nghiệp</summary>
    public string? CustomerType { get; set; }

    public string? ProvinceCode { get; set; }
    public string? DistrictCode { get; set; }
    [DisableAuditing]
    public string? Address { get; set; }
    public string? Note { get; set; }
    public CommonStatus Status { get; set; }

    public const int TaxCodeMaxLength = 14;
    public const int LegalNameMaxLength = 256;

    /// <summary>Mã số thuế: 10 chữ số, hoặc 10 chữ số + "-" + 3 chữ số. Dùng <see cref="SetTaxCode"/> để gán.</summary>
    public string? TaxCode { get; private set; }

    /// <summary>Tên pháp lý trên đăng ký kinh doanh (để xuất hoá đơn)</summary>
    public string? LegalName { get; set; }

    /// <summary>Kiểm tra MST: rỗng/null hợp lệ; có giá trị thì phải đúng 10 chữ số hoặc 10 chữ số-3 chữ số.</summary>
    public static bool IsValidTaxCode(string? taxCode)
    {
        if (string.IsNullOrWhiteSpace(taxCode)) return true;
        return System.Text.RegularExpressions.Regex.IsMatch(
            taxCode, @"^[0-9]{10}(-[0-9]{3})?\z", System.Text.RegularExpressions.RegexOptions.None);
    }

    /// <summary>Gán MST (bỏ khoảng trắng đầu/cuối; rỗng → null). Sai định dạng thì ném BusinessException.</summary>
    public void SetTaxCode(string? taxCode)
    {
        var value = string.IsNullOrWhiteSpace(taxCode) ? null : taxCode.Trim();
        if (!IsValidTaxCode(value))
            throw new Volo.Abp.BusinessException(ArilyDomainErrorCodes.CustomerTaxCodeInvalid);
        TaxCode = value;
    }

    protected Customer() { }

    public Customer(Guid id, Guid? tenantId, string code, string fullName) : base(id)
    {
        TenantId = tenantId;
        Code = code;
        FullName = fullName;
        Status = CommonStatus.Active;
    }
}
