using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.EInvoicing;

[RemoteService(IsEnabled = false)]
[Authorize(ArilyPermissions.EInvoices.Default)]
public class EInvoiceAppService : ArilyAppService, IEInvoiceAppService
{
    private readonly IRepository<EInvoice, Guid> _repository;
    private readonly EInvoiceManager _manager;

    public EInvoiceAppService(IRepository<EInvoice, Guid> repository, EInvoiceManager manager)
    {
        _repository = repository;
        _manager = manager;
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

    [Authorize(ArilyPermissions.EInvoices.Cancel)]
    public async Task<EInvoiceDto> CancelAsync(Guid id, CancelEInvoiceInput input)
    {
        var invoice = await _manager.CancelAsync(id, input.Reason);
        return ObjectMapper.Map<EInvoice, EInvoiceDto>(invoice);
    }
}
