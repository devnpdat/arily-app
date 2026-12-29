using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using System.Collections.Generic;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;

namespace Arily.Finance.FarmerBankAccounts;

/// <summary>Tài khoản ngân hàng nông dân. Không bao giờ trả số tài khoản đầy đủ, chỉ 4 số cuối.</summary>
public class FarmerBankAccountDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public string BankBin { get; set; } = default!;
    public string? BankName { get; set; }

    /// <summary>Dạng che, vd "****1234"</summary>
    public string AccountNumberMasked { get; set; } = default!;

    public string AccountNumberLast4 { get; set; } = default!;
    public string AccountHolderName { get; set; } = default!;
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; }
}

public class CreateFarmerBankAccountDto
{
    [Required]
    public Guid FarmerId { get; set; }

    [Required, StringLength(6, MinimumLength = 6)]
    public string BankBin { get; set; } = default!;

    [DisableAuditing]
    [Required, StringLength(19, MinimumLength = 6)]
    public string AccountNumber { get; set; } = default!;

    [Required, StringLength(100)]
    public string AccountHolderName { get; set; } = default!;

    public bool IsDefault { get; set; }
}

public class UpdateFarmerBankAccountDto
{
    [Required, StringLength(6, MinimumLength = 6)]
    public string BankBin { get; set; } = default!;

    [DisableAuditing]
    [Required, StringLength(19, MinimumLength = 6)]
    public string AccountNumber { get; set; } = default!;

    [Required, StringLength(100)]
    public string AccountHolderName { get; set; } = default!;

    public bool IsActive { get; set; } = true;
}

public interface IFarmerBankAccountAppService : IApplicationService
{
    Task<List<FarmerBankAccountDto>> GetListAsync(Guid farmerId);
    Task<FarmerBankAccountDto> CreateAsync(CreateFarmerBankAccountDto input);
    Task<FarmerBankAccountDto> UpdateAsync(Guid id, UpdateFarmerBankAccountDto input);
    Task<FarmerBankAccountDto> SetDefaultAsync(Guid id);
    Task DeleteAsync(Guid id);
}
