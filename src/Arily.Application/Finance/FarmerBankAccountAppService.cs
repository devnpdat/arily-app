using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Finance.FarmerBankAccounts;
using Arily.Finance.VietQr;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

[RemoteService(IsEnabled = false)]
public class FarmerBankAccountAppService : ArilyAppService, IFarmerBankAccountAppService
{
    private readonly IRepository<FarmerBankAccount, Guid> _repository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly FarmerDebtLedgerManager _lockManager;

    public FarmerBankAccountAppService(
        IRepository<FarmerBankAccount, Guid> repository,
        IRepository<Farmer, Guid> farmerRepository,
        FarmerDebtLedgerManager lockManager)
    {
        _repository = repository;
        _farmerRepository = farmerRepository;
        _lockManager = lockManager;
    }

    public async Task<List<FarmerBankAccountDto>> GetListAsync(Guid farmerId)
    {
        await EnsureFarmerAsync(farmerId);
        var query = await _repository.GetQueryableAsync();
        var items = await AsyncExecuter.ToListAsync(
            query.Where(x => x.FarmerId == farmerId)
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.CreationTime)
                .ThenBy(x => x.Id));
        return items.Select(ToDto).ToList();
    }

    public async Task<FarmerBankAccountDto> CreateAsync(CreateFarmerBankAccountDto input)
    {
        await EnsureFarmerAsync(input.FarmerId);
        await _lockManager.AcquireFarmerLockAsync(input.FarmerId);

        var query = await _repository.GetQueryableAsync();
        var hasDefault = await AsyncExecuter.AnyAsync(
            query.Where(x => x.FarmerId == input.FarmerId && x.IsDefault));

        var makeDefault = input.IsDefault || !hasDefault;
        if (makeDefault)
            await ClearDefaultAsync(input.FarmerId);

        var account = new FarmerBankAccount(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.FarmerId,
            input.BankBin,
            input.AccountNumber,
            input.AccountHolderName,
            makeDefault);

        await _repository.InsertAsync(account, autoSave: true);
        return ToDto(account);
    }

    public async Task<FarmerBankAccountDto> UpdateAsync(Guid id, UpdateFarmerBankAccountDto input)
    {
        var account = await _repository.GetAsync(id);
        await _lockManager.AcquireFarmerLockAsync(account.FarmerId);

        account.Update(input.BankBin, input.AccountNumber, input.AccountHolderName);
        account.IsActive = input.IsActive;
        if (!account.IsActive)
            account.IsDefault = false;

        await _repository.UpdateAsync(account, autoSave: true);
        return ToDto(account);
    }

    public async Task<FarmerBankAccountDto> SetDefaultAsync(Guid id)
    {
        var account = await _repository.GetAsync(id);
        if (!account.IsActive)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerBankAccountInactive);

        await _lockManager.AcquireFarmerLockAsync(account.FarmerId);
        await ClearDefaultAsync(account.FarmerId, exceptId: id);

        account.IsDefault = true;
        await _repository.UpdateAsync(account, autoSave: true);
        return ToDto(account);
    }

    public async Task DeleteAsync(Guid id)
    {
        var account = await _repository.GetAsync(id);
        await _lockManager.AcquireFarmerLockAsync(account.FarmerId);
        await _repository.DeleteAsync(account);
    }

    private async Task EnsureFarmerAsync(Guid farmerId)
    {
        // Query của repository tự lọc theo tenant hiện tại: nông dân tenant khác trả null → 404.
        var farmer = await _farmerRepository.FindAsync(farmerId);
        if (farmer == null)
            throw new EntityNotFoundException(typeof(Farmer), farmerId);
    }

    /// <summary>Bỏ cờ mặc định của các tài khoản khác (lưu ngay để không vướng unique index một-mặc-định).</summary>
    private async Task ClearDefaultAsync(Guid farmerId, Guid? exceptId = null)
    {
        var query = await _repository.GetQueryableAsync();
        var defaults = await AsyncExecuter.ToListAsync(
            query.Where(x => x.FarmerId == farmerId && x.IsDefault && (exceptId == null || x.Id != exceptId)));
        foreach (var item in defaults)
        {
            item.IsDefault = false;
            await _repository.UpdateAsync(item, autoSave: true);
        }
    }

    private static string Mask(string last4) => "****" + last4;

    private static FarmerBankAccountDto ToDto(FarmerBankAccount x) => new()
    {
        Id = x.Id,
        FarmerId = x.FarmerId,
        BankBin = x.BankBin,
        BankName = VietQrBankCatalog.Find(x.BankBin)?.ShortName,
        AccountNumberMasked = Mask(x.AccountNumberLast4),
        AccountNumberLast4 = x.AccountNumberLast4,
        AccountHolderName = x.AccountHolderName,
        IsDefault = x.IsDefault,
        IsActive = x.IsActive
    };
}
