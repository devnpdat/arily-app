using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Finance.FarmerDebtLedgers;
using Arily.Permissions;
using Arily.Privacy;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

[RemoteService(IsEnabled = false)]
public class FarmerDebtLedgerAppService : ArilyAppService, IFarmerDebtLedgerAppService
{
    private readonly IRepository<FarmerDebtLedger, Guid> _repository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;

    public FarmerDebtLedgerAppService(
        IRepository<FarmerDebtLedger, Guid> repository,
        IRepository<Farmer, Guid> farmerRepository)
    {
        _repository = repository;
        _farmerRepository = farmerRepository;
    }

    public async Task<FarmerDebtLedgerDto> GetAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);
        return ObjectMapper.Map<FarmerDebtLedger, FarmerDebtLedgerDto>(entity);
    }

    public async Task<PagedResultDto<FarmerDebtLedgerDto>> GetListAsync(GetFarmerDebtLedgerListInput input)
    {
        var query = await _repository.GetQueryableAsync();

        query = query
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.LedgerType.HasValue, x => x.LedgerType == input.LedgerType!.Value)
            .WhereIf(input.DateFrom.HasValue, x => x.TransactionDate >= input.DateFrom!.Value)
            .WhereIf(input.DateTo.HasValue, x => x.TransactionDate <= input.DateTo!.Value);

        var totalCount = query.Count();

        var items = query
            .OrderByDescending(x => x.TransactionDate)
            .Skip(input.SkipCount)
            .Take(input.MaxResultCount)
            .ToList();

        return new PagedResultDto<FarmerDebtLedgerDto>(
            totalCount,
            ObjectMapper.Map<List<FarmerDebtLedger>, List<FarmerDebtLedgerDto>>(items)
        );
    }

    /// <summary>
    /// Số dư mỗi nông dân = RunningBalance của dòng sổ ghi GẦN NHẤT (CreationTime rồi Id, giống FarmerDebtLedgerManager).
    /// Toàn bộ lọc / sắp xếp / phân trang / tổng chạy trong DB, không kéo cả sổ về bộ nhớ.
    /// </summary>
    public async Task<FarmerDebtBalanceListResultDto> GetBalancesAsync(GetFarmerDebtBalanceListInput input)
    {
        var ledgers = await _repository.GetQueryableAsync();
        var farmers = await _farmerRepository.GetQueryableAsync();

        if (!input.Filter.IsNullOrWhiteSpace())
        {
            var filter = input.Filter!.Trim();
            if (PiiPhone.LooksLikePhone(filter))
            {
                var wantedHash = PiiPhone.ComputeHash(filter);
                farmers = farmers.Where(f => f.PhoneHash == wantedHash);
            }
            else
            {
                farmers = farmers.Where(f =>
                    f.FullName.Contains(filter) ||
                    f.Code.Contains(filter) ||
                    (f.NickName != null && f.NickName.Contains(filter)));
            }
        }

        var latest = ledgers.Where(l => !ledgers.Any(o =>
            o.FarmerId == l.FarmerId &&
            (o.CreationTime > l.CreationTime || (o.CreationTime == l.CreationTime && o.Id.CompareTo(l.Id) > 0))));

        var query =
            from l in latest
            join f in farmers on l.FarmerId equals f.Id
            select new FarmerDebtBalanceDto
            {
                FarmerId = f.Id,
                FarmerCode = f.Code,
                FarmerName = f.FullName,
                PhoneNumber = f.PhoneNumber,
                Balance = l.RunningBalance,
                LastTransactionDate = l.TransactionDate
            };

        if (input.OnlyOutstanding)
            query = query.Where(x => x.Balance > 0);

        var totalCount = await AsyncExecuter.CountAsync(query);
        var totalOutstanding = totalCount == 0 ? 0m : await AsyncExecuter.SumAsync(query, x => x.Balance);

        var sorting = (input.Sorting ?? string.Empty).Trim().ToLowerInvariant();
        var ordered = sorting switch
        {
            // Ép double chỉ để sắp xếp: SQLite (môi trường test) không hỗ trợ ORDER BY trên decimal; giá trị trả về vẫn là decimal.
            "balance asc" => query.OrderBy(x => (double)x.Balance).ThenBy(x => x.FarmerId),
            "farmername" or "farmername asc" => query.OrderBy(x => x.FarmerName).ThenBy(x => x.FarmerId),
            "farmername desc" => query.OrderByDescending(x => x.FarmerName).ThenBy(x => x.FarmerId),
            _ => query.OrderByDescending(x => (double)x.Balance).ThenBy(x => x.FarmerId)
        };

        var items = await AsyncExecuter.ToListAsync(ordered.Skip(input.SkipCount).Take(input.MaxResultCount));

        if (!await AuthorizationService.IsGrantedAsync(ArilyPermissions.Pii.ViewFullPhone))
        {
            foreach (var item in items)
                item.PhoneNumber = PiiMasker.MaskPhone(item.PhoneNumber);
        }

        return new FarmerDebtBalanceListResultDto(totalCount, items, totalOutstanding);
    }
}
