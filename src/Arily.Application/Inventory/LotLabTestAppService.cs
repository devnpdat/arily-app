using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Enums;
using Arily.Inventory.Lots;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Inventory;

[RemoteService(IsEnabled = false)]
public class LotLabTestAppService : ArilyAppService, ILotLabTestAppService
{
    private readonly IRepository<LotLabTest, Guid> _labTestRepository;
    private readonly IRepository<Lot, Guid> _lotRepository;

    public LotLabTestAppService(
        IRepository<LotLabTest, Guid> labTestRepository,
        IRepository<Lot, Guid> lotRepository)
    {
        _labTestRepository = labTestRepository;
        _lotRepository = lotRepository;
    }

    public async Task<ListResultDto<LotLabTestDto>> GetListAsync(Guid lotId)
    {
        await EnsureLotAsync(lotId);
        var query = (await _labTestRepository.GetQueryableAsync())
            .Where(t => t.LotId == lotId)
            .OrderByDescending(t => t.SampledDate).ThenBy(t => t.Analyte).ThenBy(t => t.Id);
        var rows = await AsyncExecuter.ToListAsync(query);
        return new ListResultDto<LotLabTestDto>(ObjectMapper.Map<List<LotLabTest>, List<LotLabTestDto>>(rows));
    }

    public async Task<LotLabTestDto> CreateAsync(Guid lotId, CreateUpdateLotLabTestDto input)
    {
        await EnsureLotAsync(lotId);
        var entity = new LotLabTest(GuidGenerator.Create(), CurrentTenant.Id, lotId, input.Analyte,
            input.LabName, input.ReportNo, input.SampledDate, input.ResultValue, input.Unit, input.LimitValue,
            input.Result, input.Note, VietnamDate.Today(Clock.Now));
        await EnsureNotDuplicateAsync(entity.Id, lotId, entity.Analyte, entity.ReportNo);
        await _labTestRepository.InsertAsync(entity);
        return ObjectMapper.Map<LotLabTest, LotLabTestDto>(entity);
    }

    public async Task<LotLabTestDto> UpdateAsync(Guid id, CreateUpdateLotLabTestDto input)
    {
        var entity = await GetOwnedAsync(id);
        entity.Update(input.Analyte, input.LabName, input.ReportNo, input.SampledDate, input.ResultValue,
            input.Unit, input.LimitValue, input.Result, input.Note, VietnamDate.Today(Clock.Now));
        await EnsureNotDuplicateAsync(entity.Id, entity.LotId, entity.Analyte, entity.ReportNo);
        await _labTestRepository.UpdateAsync(entity);
        return ObjectMapper.Map<LotLabTest, LotLabTestDto>(entity);
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await GetOwnedAsync(id);
        await _labTestRepository.DeleteAsync(entity);
    }

    // Repository lọc theo tenant hiện tại: lô của tenant khác coi như không tồn tại.
    private async Task EnsureLotAsync(Guid lotId)
    {
        var query = (await _lotRepository.GetQueryableAsync()).Where(l => l.Id == lotId);
        if (!await AsyncExecuter.AnyAsync(query))
            throw new BusinessException(ArilyDomainErrorCodes.InventoryLotNotFound);
    }

    private async Task<LotLabTest> GetOwnedAsync(Guid id)
    {
        var query = (await _labTestRepository.GetQueryableAsync()).Where(t => t.Id == id);
        var entity = await AsyncExecuter.FirstOrDefaultAsync(query);
        if (entity == null)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestNotFound);
        return entity;
    }

    private async Task EnsureNotDuplicateAsync(Guid id, Guid lotId, LabAnalyte analyte, string reportNo)
    {
        var query = (await _labTestRepository.GetQueryableAsync())
            .Where(t => t.Id != id && t.LotId == lotId && t.Analyte == analyte && t.ReportNo == reportNo);
        if (await AsyncExecuter.AnyAsync(query))
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestDuplicate);
    }
}
