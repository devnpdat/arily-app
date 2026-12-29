using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Arily.Consents;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Arily.FarmerLinks;

/// <summary>
/// Cấp, thu hồi và tra link xem công nợ của nông dân (P1-02). Secret chỉ tồn tại trong kết quả IssueAsync,
/// DB chỉ giữ SHA-256. Không ghi secret hay SĐT ra log.
/// </summary>
public class FarmerAccessLinkManager : DomainService
{
    public const int TokenBytes = 32;
    /// <summary>32 byte → Base64Url không đệm = 43 ký tự.</summary>
    public const int TokenLength = 43;

    private readonly IRepository<FarmerAccessLink, Guid> _linkRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly IConsentChecker _consentChecker;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentUser _currentUser;

    public FarmerAccessLinkManager(
        IRepository<FarmerAccessLink, Guid> linkRepository,
        IRepository<Farmer, Guid> farmerRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        IConsentChecker consentChecker,
        IDataFilter dataFilter,
        ICurrentUser currentUser)
    {
        _linkRepository = linkRepository;
        _farmerRepository = farmerRepository;
        _debtLedgerManager = debtLedgerManager;
        _consentChecker = consentChecker;
        _dataFilter = dataFilter;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Cấp link. Idempotent theo ClientRequestId: gọi lại trả link cũ với Secret = null.
    /// Thiếu consent DebtView/WebLink → FarmerLinkNoConsent.
    /// </summary>
    public async Task<(FarmerAccessLink Link, string? Secret)> IssueAsync(
        Guid farmerId, Guid clientRequestId, int? validDays)
    {
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);

        var existingQuery = (await _linkRepository.GetQueryableAsync()).Where(x => x.ClientRequestId == clientRequestId);
        var existing = await AsyncExecuter.FirstOrDefaultAsync(existingQuery);
        if (existing != null)
        {
            if (existing.FarmerId != farmerId)
                throw new EntityNotFoundException(typeof(FarmerAccessLink), clientRequestId);
            return (existing, null);
        }

        var days = validDays ?? FarmerAccessLink.DefaultValidDays;
        if (days < 1 || days > FarmerAccessLink.MaxValidDays)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerLinkInvalidValidDays);

        var farmerQuery = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == farmerId);
        var farmer = await AsyncExecuter.FirstOrDefaultAsync(farmerQuery)
            ?? throw new EntityNotFoundException(typeof(Farmer), farmerId);
        if (farmer.Status != FarmerStatus.Active)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerLinkFarmerInactive);

        if (!await _consentChecker.HasConsentAsync(farmerId, ConsentPurpose.DebtView, ConsentChannel.WebLink))
            throw new BusinessException(ArilyDomainErrorCodes.FarmerLinkNoConsent);

        var secret = GenerateSecret();
        var link = FarmerAccessLink.Create(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            farmerId,
            ComputeHash(secret),
            secret[..FarmerAccessLink.TokenPrefixLength],
            FarmerLinkScope.DebtView,
            Clock.Now.AddDays(days),
            _currentUser.Id,
            clientRequestId);

        await _linkRepository.InsertAsync(link, autoSave: true);
        return (link, secret);
    }

    /// <summary>Thu hồi 1 link của tenant hiện tại. Đã thu hồi rồi thì giữ nguyên.</summary>
    public async Task<FarmerAccessLink> RevokeAsync(Guid linkId, string? reason)
    {
        var query = (await _linkRepository.GetQueryableAsync()).Where(x => x.Id == linkId);
        var link = await AsyncExecuter.FirstOrDefaultAsync(query)
            ?? throw new EntityNotFoundException(typeof(FarmerAccessLink), linkId);

        await _debtLedgerManager.AcquireFarmerLockAsync(link.FarmerId);

        if (link.Revoke(Clock.Now, _currentUser.Id, reason))
            await _linkRepository.UpdateAsync(link, autoSave: true);
        return link;
    }

    /// <summary>Thu hồi mọi link còn hiệu lực của nông dân (vd khi rút consent). Trả số link vừa thu hồi.</summary>
    public async Task<int> RevokeAllForFarmerAsync(Guid farmerId, string? reason)
    {
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);

        var query = (await _linkRepository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId && x.RevokedAt == null);
        var links = await AsyncExecuter.ToListAsync(query);

        var now = Clock.Now;
        var count = 0;
        foreach (var link in links)
        {
            if (link.Revoke(now, _currentUser.Id, reason))
            {
                await _linkRepository.UpdateAsync(link, autoSave: true);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Tra link theo secret, KHÔNG phụ thuộc tenant hiện tại (người xem ẩn danh): tắt filter IMultiTenant đúng cho 1 truy vấn.
    /// Trả null khi secret sai định dạng hoặc không có. Nơi gọi phải CurrentTenant.Change(link.TenantId) cho phần còn lại.
    /// </summary>
    public async Task<FarmerAccessLink?> FindBySecretAsync(string? secret)
    {
        if (!IsWellFormed(secret))
            return null;

        var hash = ComputeHash(secret!);
        FarmerAccessLink? link;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var query = (await _linkRepository.GetQueryableAsync()).Where(x => x.TokenHash == hash);
            link = await AsyncExecuter.FirstOrDefaultAsync(query);
        }

        if (link == null)
            return null;

        var expected = Encoding.ASCII.GetBytes(hash);
        var actual = Encoding.ASCII.GetBytes(link.TokenHash);
        return CryptographicOperations.FixedTimeEquals(expected, actual) ? link : null;
    }

    public static bool IsWellFormed(string? secret)
    {
        if (secret == null || secret.Length != TokenLength)
            return false;
        foreach (var c in secret)
        {
            var ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
            if (!ok)
                return false;
        }
        return true;
    }

    public static string GenerateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenBytes);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static string ComputeHash(string secret)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
