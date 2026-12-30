using System;
using Arily.Finance.VietQr;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Finance;

/// <summary>
/// Tài khoản ngân hàng của nông dân để nhận tiền chuyển khoản.
/// Số tài khoản đang lưu bản rõ (P1-09b sẽ mã hoá); không ghi ra log/audit.
/// </summary>
public class FarmerBankAccount : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxAccountHolderNameLength = 100;

    public Guid? TenantId { get; set; }
    public Guid FarmerId { get; set; }

    /// <summary>Mã BIN ngân hàng (6 số, theo NAPAS)</summary>
    public string BankBin { get; private set; } = default!;

    /// <summary>Số tài khoản (bản rõ ở bước này; sẽ đổi sang mã hoá ở P1-09b)</summary>
    [DisableAuditing]
    public string AccountNumber { get; private set; } = default!;

    public string AccountNumberLast4 { get; private set; } = default!;
    public string AccountHolderName { get; private set; } = default!;
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;

    protected FarmerBankAccount() { }

    public FarmerBankAccount(
        Guid id,
        Guid? tenantId,
        Guid farmerId,
        string bankBin,
        string accountNumber,
        string accountHolderName,
        bool isDefault) : base(id)
    {
        TenantId = tenantId;
        FarmerId = farmerId;
        IsDefault = isDefault;
        Update(bankBin, accountNumber, accountHolderName);
    }

    public void Update(string bankBin, string accountNumber, string accountHolderName)
    {
        if (!VietQrBankCatalog.IsKnown(bankBin))
            throw new BusinessException(ArilyDomainErrorCodes.FarmerBankAccountBinInvalid);
        if (!VietQrPayloadBuilder.IsValidAccountNumber(accountNumber))
            throw new BusinessException(ArilyDomainErrorCodes.FarmerBankAccountNumberInvalid);
        var holder = accountHolderName?.Trim();
        if (string.IsNullOrEmpty(holder) || holder.Length > MaxAccountHolderNameLength)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerBankAccountHolderInvalid);

        BankBin = bankBin;
        AccountNumber = accountNumber;
        AccountNumberLast4 = accountNumber[^4..];
        AccountHolderName = holder;
    }

    /// <summary>
    /// Ẩn danh hoá theo yêu cầu chủ thể dữ liệu: che số tài khoản (giữ 4 số cuối để đối soát),
    /// thay tên chủ TK, ngừng dùng. Gán thẳng, không qua validate của Update.
    /// </summary>
    public void Anonymize(string holderName)
    {
        AccountNumber = "****" + AccountNumberLast4;
        AccountHolderName = holderName;
        IsActive = false;
        IsDefault = false;
    }
}
