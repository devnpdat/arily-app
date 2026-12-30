using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Permissions;
using Arily.Settings;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.SettingManagement;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.EInvoicing;

[RemoteService(IsEnabled = false)]
[Authorize(ArilyPermissions.EInvoices.Default)]
public class EInvoiceAppService : ArilyAppService, IEInvoiceAppService
{
    private readonly IRepository<EInvoice, Guid> _repository;
    private readonly EInvoiceManager _manager;

    private readonly EInvoiceSellerProvider _sellerProvider;
    private readonly ISettingManager _settingManager;

    public EInvoiceAppService(
        IRepository<EInvoice, Guid> repository,
        EInvoiceManager manager,
        EInvoiceSellerProvider sellerProvider,
        ISettingManager settingManager)
    {
        _repository = repository;
        _manager = manager;
        _sellerProvider = sellerProvider;
        _settingManager = settingManager;
    }

    public async Task<EInvoiceDto> GetAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);
        return ObjectMapper.Map<EInvoice, EInvoiceDto>(entity);
    }

    public async Task<PagedResultDto<EInvoiceDto>> GetListAsync(GetEInvoiceListInput input)
    {
        var query = (await _repository.GetQueryableAsync())
            .WhereIf(input.SalesOrderId.HasValue, x => x.SalesOrderId == input.SalesOrderId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<EInvoiceDto>(
            totalCount,
            ObjectMapper.Map<List<EInvoice>, List<EInvoiceDto>>(items));
    }

    [Authorize(ArilyPermissions.EInvoices.Issue)]
    public async Task<EInvoiceDto> RequestIssueAsync(Guid salesOrderId)
    {
        var invoice = await _manager.RequestIssueAsync(salesOrderId);
        return ObjectMapper.Map<EInvoice, EInvoiceDto>(invoice);
    }

    [Authorize(ArilyPermissions.EInvoices.Issue)]
    public async Task<EInvoiceDto> RetryAsync(Guid id)
    {
        var invoice = await _manager.RetryAsync(id);
        return ObjectMapper.Map<EInvoice, EInvoiceDto>(invoice);
    }

    [Authorize(ArilyPermissions.EInvoices.Settings)]
    public async Task<EInvoiceSellerSettingsDto> GetSellerSettingsAsync()
    {
        var seller = await _sellerProvider.GetAsync();
        return ToDto(seller);
    }

    [Authorize(ArilyPermissions.EInvoices.Settings)]
    public async Task<EInvoiceSellerSettingsDto> UpdateSellerSettingsAsync(EInvoiceSellerSettingsDto input)
    {
        // Chuẩn hoá và kiểm tra MST trước khi ghi bất kỳ trường nào.
        var taxCode = EInvoiceSellerProvider.NormalizeTaxCode(input.TaxCode);

        await SetAsync(ArilySettings.EInvoiceSellerName, input.Name);
        await SetAsync(ArilySettings.EInvoiceSellerTaxCode, taxCode);
        await SetAsync(ArilySettings.EInvoiceSellerAddress, input.Address);
        await SetAsync(ArilySettings.EInvoiceSellerPhone, input.Phone);
        await SetAsync(ArilySettings.EInvoiceSellerEmail, input.Email);
        await SetAsync(ArilySettings.EInvoiceSellerBankAccount, input.BankAccount);

        return await GetSellerSettingsAsync();
    }

    private Task SetAsync(string name, string? value)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return _settingManager.SetForCurrentTenantAsync(name, trimmed);
    }

    private static EInvoiceSellerSettingsDto ToDto(EInvoiceParty seller) => new()
    {
        Name = seller.Name,
        TaxCode = seller.TaxCode,
        Address = seller.Address,
        Phone = seller.Phone,
        Email = seller.Email,
        BankAccount = seller.BankAccount
    };

    [Authorize(ArilyPermissions.EInvoices.Cancel)]
    public async Task<EInvoiceDto> CancelAsync(Guid id, CancelEInvoiceInput input)
    {
        var invoice = await _manager.CancelAsync(id, input.Reason);
        return ObjectMapper.Map<EInvoice, EInvoiceDto>(invoice);
    }
}
