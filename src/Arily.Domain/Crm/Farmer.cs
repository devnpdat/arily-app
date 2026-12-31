using System;
using Arily.Enums;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Crm;

public class Farmer : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public string Code { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public string? NickName { get; set; }
    private string _phoneNumber = null!;

    /// <summary>SĐT (mã hoá khi lưu DB). Gán giá trị sẽ tự cập nhật <see cref="PhoneHash"/>.</summary>
    // [DisableAuditing] trên các cột PII mã hoá: entity history ghi giá trị trước ValueConverter, tức bản rõ (W-18 #4c).
    [DisableAuditing]
    public string PhoneNumber
    {
        get => _phoneNumber;
        set
        {
            _phoneNumber = value;
            PhoneHash = Arily.Privacy.PiiPhone.ComputeHash(value);
        }
    }

    /// <summary>Blind index (HMAC-SHA256 hex) của SĐT đã chuẩn hoá, dùng để tìm chính xác theo SĐT.</summary>
    public string? PhoneHash { get; set; }

    public string? ProvinceCode { get; set; }
    public string? DistrictCode { get; set; }
    public string? WardCode { get; set; }
    [DisableAuditing]
    public string? Address { get; set; }
    [DisableAuditing]
    public double? Latitude { get; set; }
    [DisableAuditing]
    public double? Longitude { get; set; }

    /// <summary>Điểm uy tín nội bộ (0–100)</summary>
    public int ReputationScore { get; set; }

    public string? Note { get; set; }
    public FarmerStatus Status { get; set; }

    /// <summary>Khoá idempotency khi app tạo nông dân lúc offline (W-11). Null với nông dân tạo trực tiếp.</summary>
    public string? ClientRequestId { get; set; }

    protected Farmer() { }

    public Farmer(Guid id, Guid? tenantId, string code, string fullName, string phoneNumber) : base(id)
    {
        TenantId = tenantId;
        Code = code;
        FullName = fullName;
        PhoneNumber = phoneNumber;
        ReputationScore = 0;
        Status = FarmerStatus.Active;
    }

    // ── P2-08: quyền của chủ thể dữ liệu (NĐ 13/2023). Phần dưới đây thêm riêng, không đụng các thuộc tính trên. ──

    public const string AnonymizedFullName = "Đã ẩn danh";
    public const string AnonymizedPhonePrefix = "ANON-";

    public bool IsAnonymized { get; private set; }
    public DateTime? AnonymizedAt { get; private set; }

    /// <summary>Ghi đè toàn bộ thông tin định danh và văn bản tự do. Mã nông dân (Code) giữ nguyên để đối soát sổ sách.</summary>
    public void Anonymize(DateTime now)
    {
        FullName = AnonymizedFullName;
        PhoneNumber = AnonymizedPhonePrefix + Id.ToString("N")[..8];
        NickName = null;
        ProvinceCode = null;
        DistrictCode = null;
        WardCode = null;
        Address = null;
        Latitude = null;
        Longitude = null;
        Note = null;
        IsAnonymized = true;
        AnonymizedAt = now;
    }
}
