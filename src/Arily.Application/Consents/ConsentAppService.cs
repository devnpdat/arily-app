using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Arily.Consents;

/// <summary>Consent của nông dân. Quyền kiểm tra ở Controller. Không log ghi chú chứng cứ.</summary>
[RemoteService(IsEnabled = false)]
public class ConsentAppService : ArilyAppService, IConsentAppService
{
    private readonly IRepository<ConsentRecord, Guid> _repository;
    private readonly IRepository<Crm.Farmer, Guid> _farmerRepository;
    private readonly ConsentManager _consentManager;

    public ConsentAppService(
        IRepository<ConsentRecord, Guid> repository,
        IRepository<Crm.Farmer, Guid> farmerRepository,
        ConsentManager consentManager)
    {
        _repository = repository;
        _farmerRepository = farmerRepository;
        _consentManager = consentManager;
    }

    public async Task<List<ConsentDto>> GetListAsync(Guid farmerId)
    {
        var farmerQuery = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == farmerId);
        if (!await AsyncExecuter.AnyAsync(farmerQuery))
            throw new EntityNotFoundException(typeof(Crm.Farmer), farmerId);

        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId)
            .OrderByDescending(x => x.RecordedAt);
        var items = await AsyncExecuter.ToListAsync(query);
        var now = Clock.Now;
        return items.Select(x => Map(x, now)).ToList();
    }

    public async Task<ConsentDto> GrantAsync(Guid farmerId, GrantConsentInput input)
    {
        var record = await _consentManager.GrantAsync(
            farmerId, input.Purpose, input.Channel, input.CollectedVia, input.GrantedAt,
            input.EvidenceBlobName, input.EvidenceNote, input.ExpiresAt, input.ClientRequestId);
        return Map(record, Clock.Now);
    }

    public async Task<ConsentDto> RevokeAsync(Guid farmerId, Guid id, RevokeConsentInput input)
    {
        var record = await _consentManager.RevokeAsync(farmerId, id, input.Via);
        return Map(record, Clock.Now);
    }

    private static ConsentDto Map(ConsentRecord x, DateTime now) => new()
    {
        Id = x.Id,
        FarmerId = x.FarmerId,
        Purpose = x.Purpose,
        Channel = x.Channel,
        PolicyVersionId = x.PolicyVersionId,
        CollectedVia = x.CollectedVia,
        GrantedAt = x.GrantedAt,
        RecordedAt = x.RecordedAt,
        RecordedByUserId = x.RecordedByUserId,
        EvidenceBlobName = x.EvidenceBlobName,
        EvidenceNote = x.EvidenceNote,
        WithdrawnAt = x.WithdrawnAt,
        WithdrawnVia = x.WithdrawnVia,
        WithdrawnByUserId = x.WithdrawnByUserId,
        ExpiresAt = x.ExpiresAt,
        IsEffective = x.IsValid(now)
    };
}
