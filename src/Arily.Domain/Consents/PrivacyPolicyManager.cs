using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Arily.Consents;

/// <summary>Tạo và kích hoạt phiên bản chính sách. Mỗi tenant chỉ một bản IsCurrent.</summary>
public class PrivacyPolicyManager : DomainService
{
    private readonly IRepository<PrivacyPolicyVersion, Guid> _repository;

    public PrivacyPolicyManager(IRepository<PrivacyPolicyVersion, Guid> repository)
    {
        _repository = repository;
    }

    public async Task<PrivacyPolicyVersion> CreateAsync(string title, string contentText, string? purposesJson)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > PrivacyPolicyVersion.TitleMaxLength
            || string.IsNullOrWhiteSpace(contentText) || contentText.Length > PrivacyPolicyVersion.ContentTextMaxLength
            || (purposesJson != null && purposesJson.Length > PrivacyPolicyVersion.PurposesJsonMaxLength))
            throw new BusinessException(ArilyDomainErrorCodes.PrivacyPolicyInvalid);

        var maxQuery = (await _repository.GetQueryableAsync()).Select(x => (int?)x.VersionNo);
        var max = await AsyncExecuter.MaxAsync(maxQuery) ?? 0;

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contentText))).ToLowerInvariant();
        var version = new PrivacyPolicyVersion(
            GuidGenerator.Create(), CurrentTenant.Id, max + 1, title.Trim(), contentText, hash, purposesJson);

        return await _repository.InsertAsync(version, autoSave: true);
    }

    /// <summary>Đặt phiên bản làm hiện hành, tắt các bản khác của tenant.</summary>
    public async Task<PrivacyPolicyVersion> ActivateAsync(Guid id)
    {
        var all = await AsyncExecuter.ToListAsync((await _repository.GetQueryableAsync()).Where(x => x.IsCurrent || x.Id == id));
        var target = all.FirstOrDefault(x => x.Id == id)
            ?? throw new EntityNotFoundException(typeof(PrivacyPolicyVersion), id);

        foreach (var other in all.Where(x => x.Id != id && x.IsCurrent))
        {
            other.Deactivate();
            // Lưu ngay để bản cũ tắt trước khi bản mới bật (unique index lọc IsCurrent).
            await _repository.UpdateAsync(other, autoSave: true);
        }

        target.Activate(Clock.Now);
        await _repository.UpdateAsync(target, autoSave: true);
        return target;
    }

    public async Task<PrivacyPolicyVersion?> GetCurrentAsync()
    {
        var query = (await _repository.GetQueryableAsync()).Where(x => x.IsCurrent);
        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }
}
