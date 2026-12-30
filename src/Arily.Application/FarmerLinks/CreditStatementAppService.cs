using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Finance;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;

namespace Arily.FarmerLinks;

/// <summary>
/// P3-07: xác minh công khai + quản lý (xem, thu hồi) bản sao sổ. Không log SĐT, tên, mã xác minh.
/// </summary>
[RemoteService(IsEnabled = false)]
[DisableAuditing]
public class CreditStatementAppService : ArilyAppService, ICreditStatementAppService
{
    private readonly IRepository<CreditStatementIssue, Guid> _repository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly CreditStatementSigner _signer;
    private readonly ITenantStore _tenantStore;

    public CreditStatementAppService(
        IRepository<CreditStatementIssue, Guid> repository,
        IRepository<Farmer, Guid> farmerRepository,
        CreditStatementSigner signer,
        ITenantStore tenantStore)
    {
        _repository = repository;
        _farmerRepository = farmerRepository;
        _signer = signer;
        _tenantStore = tenantStore;
    }

    [AllowAnonymous]
    public async Task<CreditStatementVerifyResult> VerifyAsync(string? referenceNo, string? code)
    {
        var invalid = new CreditStatementVerifyResult { Status = CreditStatementVerifyStatus.Invalid };
        var reference = (referenceNo ?? string.Empty).Trim();
        if (reference.Length == 0 || reference.Length > CreditStatementIssue.ReferenceNoMaxLength)
            return invalid;

        CreditStatementIssue? issue;
        // Trang công khai không có tenant: tra theo số tham chiếu duy nhất rồi mới chuyển sang tenant của bản sao.
        using (DataFilter.Disable<IMultiTenant>())
        {
            var query = (await _repository.GetQueryableAsync()).Where(x => x.ReferenceNo == reference);
            issue = await AsyncExecuter.FirstOrDefaultAsync(query);
        }

        // Mã sai và số tham chiếu không có trả cùng kết quả, không lộ bản nào tồn tại.
        if (issue == null || !CreditStatementSigner.IsCodeValid(issue.Signature, code))
            return invalid;

        var status = issue.IsRevoked ? CreditStatementVerifyStatus.Revoked
            : issue.IsExpiredAt(Clock.Now) ? CreditStatementVerifyStatus.Expired
            : CreditStatementVerifyStatus.Valid;

        string? tenantName = null;
        string? maskedName = null;
        using (CurrentTenant.Change(issue.TenantId))
        {
            if (issue.TenantId.HasValue)
                tenantName = (await _tenantStore.FindAsync(issue.TenantId.Value))?.Name;
            var farmerQuery = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == issue.FarmerId);
            var farmer = await AsyncExecuter.FirstOrDefaultAsync(farmerQuery);
            maskedName = MaskName(farmer?.FullName);
        }

        return new CreditStatementVerifyResult
        {
            Status = status,
            TenantName = tenantName ?? "Arily",
            PeriodFrom = issue.PeriodFrom,
            PeriodTo = issue.PeriodTo,
            TotalGoodsAmount = issue.TotalGoodsAmount,
            EndingBalance = issue.EndingBalance,
            MaskedFarmerName = maskedName
        };
    }

    [Authorize(ArilyPermissions.CreditStatements.Default)]
    public async Task<List<CreditStatementIssueDto>> GetListAsync(Guid farmerId)
    {
        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId)
            .OrderByDescending(x => x.IssuedAt);
        var items = await AsyncExecuter.ToListAsync(query);
        var now = Clock.Now;
        return items.Select(x => ToDto(x, now)).ToList();
    }

    [Authorize(ArilyPermissions.CreditStatements.Revoke)]
    public async Task<CreditStatementIssueDto> RevokeAsync(Guid id, RevokeCreditStatementInput input)
    {
        var issue = await AsyncExecuter.FirstOrDefaultAsync((await _repository.GetQueryableAsync()).Where(x => x.Id == id))
            ?? throw new BusinessException(ArilyDomainErrorCodes.CreditStatementNotFound);
        var now = Clock.Now;
        issue.Revoke(now, input?.Reason);
        await _repository.UpdateAsync(issue, autoSave: true);
        return ToDto(issue, now);
    }

    /// <summary>"Nguyễn Văn An" → "N*** V*** A*** " thu gọn: chữ đầu của từng từ kèm *** (từ cuối chỉ giữ chữ đầu), ví dụ "N*** V*** A".</summary>
    public static string MaskName(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return "***";
        var masked = parts.Select((p, i) => i == parts.Length - 1 ? char.ToUpperInvariant(p[0]).ToString() : char.ToUpperInvariant(p[0]) + "***");
        return string.Join(' ', masked);
    }

    private static CreditStatementIssueDto ToDto(CreditStatementIssue x, DateTime now) => new()
    {
        Id = x.Id,
        FarmerId = x.FarmerId,
        ReferenceNo = x.ReferenceNo,
        PeriodFrom = x.PeriodFrom,
        PeriodTo = x.PeriodTo,
        TotalGoodsAmount = x.TotalGoodsAmount,
        TotalPaidAmount = x.TotalPaidAmount,
        EndingBalance = x.EndingBalance,
        IssuedAt = x.IssuedAt,
        ExpiresAt = x.ExpiresAt,
        RevokedAt = x.RevokedAt,
        RevokeReason = x.RevokeReason,
        Status = x.IsRevoked ? CreditStatementVerifyStatus.Revoked
            : x.IsExpiredAt(now) ? CreditStatementVerifyStatus.Expired
            : CreditStatementVerifyStatus.Valid
    };
}
