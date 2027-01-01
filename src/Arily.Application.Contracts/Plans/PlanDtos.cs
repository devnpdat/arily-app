using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using System;

namespace Arily.Plans;

/// <summary>Số nguyên -1 nghĩa là không giới hạn.</summary>
public class PlanDto
{
    public string Plan { get; set; } = string.Empty;
    public int MaxUsers { get; set; }
    public int MaxPurchaseTicketsPerMonth { get; set; }
    public int MaxDevices { get; set; }
    public bool ExcelExport { get; set; }
    public bool IsHost { get; set; }

    /// <summary>Số người dùng hiện có (chỉ điền ở GET current).</summary>
    public long? UsedUsers { get; set; }

    /// <summary>Số phiếu cân đã tạo trong tháng (chỉ điền ở GET current).</summary>
    public int? UsedTicketsThisMonth { get; set; }
}

public class SetTenantPlanInput
{
    /// <summary>Trial | Basic | Pro</summary>
    [Required]
    [StringLength(32)]
    public string Plan { get; set; } = string.Empty;
}

public interface IPlanAppService : IApplicationService
{
    Task<PlanDto> GetCurrentAsync();

    /// <summary>Chỉ host. Ghi toàn bộ giá trị của gói vào FeatureValues của tenant.</summary>
    Task<PlanDto> SetTenantPlanAsync(Guid id, SetTenantPlanInput input);
}

public class SignupInput
{
    [Required]
    [StringLength(128)]
    public string CompanyName { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    /// <summary>Số di động Việt Nam; được chuẩn hoá về +84xxxxxxxxx.</summary>
    [Required]
    [StringLength(32)]
    public string Phone { get; set; } = string.Empty;

    [Required]
    [StringLength(128)]
    [DisableAuditing]
    public string Password { get; set; } = string.Empty;
}

public class SignupResultDto
{
    /// <summary>Tên tenant (sinh tự động) dùng để đăng nhập.</summary>
    public string TenantName { get; set; } = string.Empty;

    public string AdminUserName { get; set; } = string.Empty;
    public string Plan { get; set; } = string.Empty;
}

public interface ISignupAppService : IApplicationService
{
    Task<SignupResultDto> SignupAsync(SignupInput input);
}
