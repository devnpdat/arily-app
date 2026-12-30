using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Arily.Settings;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Settings;

namespace Arily.EInvoicing;

/// <summary>
/// Thông tin người bán trên hoá đơn: ABP Setting theo tenant (khoá Arily.EInvoice.Seller.*),
/// từng trường chưa đặt thì dùng cấu hình chung App:EInvoice:Seller:*.
/// </summary>
public class EInvoiceSellerProvider : ITransientDependency
{
    private static readonly Regex TaxCodePattern = new(@"^[0-9]{10}(-?[0-9]{3})?\z", RegexOptions.Compiled);

    private readonly ISettingProvider _settingProvider;
    private readonly IConfiguration _configuration;

    public EInvoiceSellerProvider(ISettingProvider settingProvider, IConfiguration configuration)
    {
        _settingProvider = settingProvider;
        _configuration = configuration;
    }

    /// <summary>Bỏ khoảng trắng, "NNNNNNNNNNNNN" (13 số) thành "NNNNNNNNNN-NNN". Rỗng thành null. Sai định dạng thì ném BusinessException.</summary>
    public static string? NormalizeTaxCode(string? taxCode)
    {
        if (string.IsNullOrWhiteSpace(taxCode))
            return null;

        var value = Regex.Replace(taxCode, @"\s+", string.Empty);
        if (!TaxCodePattern.IsMatch(value))
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceSellerTaxCodeInvalid);

        return value.Contains('-') || value.Length == 10 ? value : value[..10] + "-" + value[10..];
    }

    public async Task<EInvoiceParty> GetAsync()
    {
        return new EInvoiceParty
        {
            Name = await GetAsync(ArilySettings.EInvoiceSellerName, "Name") ?? string.Empty,
            TaxCode = await GetAsync(ArilySettings.EInvoiceSellerTaxCode, "TaxCode"),
            Address = await GetAsync(ArilySettings.EInvoiceSellerAddress, "Address"),
            Phone = await GetAsync(ArilySettings.EInvoiceSellerPhone, "Phone"),
            Email = await GetAsync(ArilySettings.EInvoiceSellerEmail, "Email"),
            BankAccount = await GetAsync(ArilySettings.EInvoiceSellerBankAccount, "BankAccount")
        };
    }

    /// <summary>Người bán bắt buộc có tên và MST hợp lệ. Thiếu thì ném <see cref="ArilyDomainErrorCodes.EInvoiceSellerInfoMissing"/>.</summary>
    public async Task<EInvoiceParty> GetRequiredAsync()
    {
        var seller = await GetAsync();
        if (string.IsNullOrWhiteSpace(seller.Name) || string.IsNullOrWhiteSpace(seller.TaxCode))
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceSellerInfoMissing);

        seller.TaxCode = NormalizeTaxCode(seller.TaxCode);
        return seller;
    }

    private async Task<string?> GetAsync(string settingName, string configKey)
    {
        var value = await _settingProvider.GetOrNullAsync(settingName);
        if (string.IsNullOrWhiteSpace(value))
            value = _configuration["App:EInvoice:Seller:" + configKey];
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
