using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Finance;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Arily.Consents;

/// <summary>
/// Ghi nhận và rút consent của nông dân (P1-09). Khoá theo nông dân (dùng chung khoá của FarmerDebtLedgerManager, giữ đến hết UoW).
/// Sau khi ghi DB (autoSave) thì xoá cache HasConsent, nên lần hỏi kế tiếp trong cùng request đọc lại DB.
/// Không ghi SĐT hay nội dung ghi chú chứng cứ ra log.
/// </summary>
public class ConsentManager : DomainService
{
    private readonly IRepository<ConsentRecord, Guid> _consentRepository;
    private readonly IRepository<PrivacyPolicyVersion, Guid> _policyRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly IConsentCache _cache;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWorkManager _uowManager;
    private readonly FarmerAccessLinkManager _linkManager;

    public ConsentManager(
        IRepository<ConsentRecord, Guid> consentRepository,
        IRepository<PrivacyPolicyVersion, Guid> policyRepository,
        IRepository<Farmer, Guid> farmerRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        IConsentCache cache,
        ICurrentUser currentUser,
        IUnitOfWorkManager uowManager,
        FarmerAccessLinkManager linkManager)
    {
        _linkManager = linkManager;
        _currentUser = currentUser;
        _uowManager = uowManager;
        _consentRepository = consentRepository;
        _policyRepository = policyRepository;
        _farmerRepository = farmerRepository;
        _debtLedgerManager = debtLedgerManager;
        _cache = cache;
    }

    /// <summary>
    /// Ghi nhận đồng ý. Idempotent theo ClientRequestId; đã có bản hiệu lực cùng (nông dân, mục đích, kênh) thì trả bản đó.
    /// Chưa có phiên bản chính sách hiện hành → BusinessException. Nông dân không thuộc tenant → EntityNotFoundException.
    /// </summary>
    public async Task<ConsentRecord> GrantAsync(
        Guid farmerId,
        ConsentPurpose purpose,
        ConsentChannel channel,
        ConsentCollectedVia collectedVia,
        DateTime? grantedAt,
        string? evidenceBlobName,
        string? evidenceNote,
        DateTime? expiresAt,
        Guid clientRequestId)
    {
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);

        var existingRequest = await FindByClientRequestIdAsync(clientRequestId);
        if (existingRequest != null)
        {
            if (existingRequest.FarmerId != farmerId)
                throw new EntityNotFoundException(typeof(ConsentRecord), clientRequestId);
            return existingRequest;
        }

        // Bản giấy / nói miệng bắt buộc có bằng chứng (spec AC-02).
        if ((collectedVia == ConsentCollectedVia.Paper || collectedVia == ConsentCollectedVia.Verbal)
            && string.IsNullOrWhiteSpace(evidenceBlobName) && string.IsNullOrWhiteSpace(evidenceNote))
            throw new BusinessException(ArilyDomainErrorCodes.ConsentEvidenceRequired);

        await EnsureFarmerAsync(farmerId);

        var now = Clock.Now;
        var granted = grantedAt ?? now;
        if (granted > now.AddMinutes(5))
            throw new BusinessException(ArilyDomainErrorCodes.ConsentInvalidGrantedAt);

        var query = (await _consentRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId && x.Purpose == purpose && x.Channel == channel)
            .Where(ConsentRecord.IsValidAt(now));
        var effective = await AsyncExecuter.FirstOrDefaultAsync(query);
        if (effective != null)
            return effective;

        var policyQuery = (await _policyRepository.GetQueryableAsync()).Where(x => x.IsCurrent);
        var policy = await AsyncExecuter.FirstOrDefaultAsync(policyQuery)
            ?? throw new BusinessException(ArilyDomainErrorCodes.ConsentNoCurrentPolicy);

        var record = ConsentRecord.Create(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            farmerId,
            purpose,
            channel,
            policy.Id,
            collectedVia,
            granted,
            now,
            _currentUser.Id,
            evidenceBlobName,
            evidenceNote,
            expiresAt,
            clientRequestId);

        await _consentRepository.InsertAsync(record, autoSave: true);
        await InvalidateAsync(farmerId, purpose, channel);
        return record;
    }

    /// <summary>Rút consent theo Id. Đã rút rồi thì trả bản ghi hiện có. Không thuộc nông dân/tenant → EntityNotFoundException.</summary>
    public async Task<ConsentRecord> RevokeAsync(Guid farmerId, Guid consentId, ConsentCollectedVia via)
    {
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);

        var query = (await _consentRepository.GetQueryableAsync())
            .Where(x => x.Id == consentId && x.FarmerId == farmerId);
        var record = await AsyncExecuter.FirstOrDefaultAsync(query)
            ?? throw new EntityNotFoundException(typeof(ConsentRecord), consentId);

        if (record.Withdraw(Clock.Now, via, _currentUser.Id))
        {
            await _consentRepository.UpdateAsync(record, autoSave: true);

            // Rút đồng ý xem công nợ thì mọi link đã cấp mất hiệu lực, cùng UoW (P1-02).
            if (record.Purpose == ConsentPurpose.DebtView)
                await _linkManager.RevokeAllForFarmerAsync(farmerId, "ConsentWithdrawn");
        }

        await InvalidateAsync(farmerId, record.Purpose, record.Channel);
        return record;
    }

    /// <summary>
    /// Xoá cache ngay (cùng request đọc lại DB), và xoá lần nữa sau khi UoW commit: request khác có thể đọc DB
    /// trước commit rồi ghi lại giá trị cũ vào cache trong khoảng giữa hai lần.
    /// </summary>
    private async Task InvalidateAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel)
    {
        var tenantId = CurrentTenant.Id;
        await _cache.InvalidateAsync(tenantId, farmerId, purpose, channel);
        _uowManager.Current?.OnCompleted(() => _cache.InvalidateAsync(tenantId, farmerId, purpose, channel));
    }

    private async Task<ConsentRecord?> FindByClientRequestIdAsync(Guid clientRequestId)
    {
        var query = (await _consentRepository.GetQueryableAsync()).Where(x => x.ClientRequestId == clientRequestId);
        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }

    private async Task EnsureFarmerAsync(Guid farmerId)
    {
        var query = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == farmerId);
        if (!await AsyncExecuter.AnyAsync(query))
            throw new EntityNotFoundException(typeof(Farmer), farmerId);
    }
}
