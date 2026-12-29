using System;
using System.Threading.Tasks;
using Volo.Abp;

namespace Arily.Consents;

[RemoteService(IsEnabled = false)]
public class PrivacyPolicyAppService : ArilyAppService, IPrivacyPolicyAppService
{
    private readonly PrivacyPolicyManager _manager;

    public PrivacyPolicyAppService(PrivacyPolicyManager manager)
    {
        _manager = manager;
    }

    public async Task<PrivacyPolicyVersionDto> CreateAsync(CreatePrivacyPolicyVersionInput input)
        => Map(await _manager.CreateAsync(input.Title, input.ContentText, input.PurposesJson));

    public async Task<PrivacyPolicyVersionDto> ActivateAsync(Guid id)
        => Map(await _manager.ActivateAsync(id));

    public async Task<PrivacyPolicyVersionDto?> GetCurrentAsync()
    {
        var current = await _manager.GetCurrentAsync();
        return current == null ? null : Map(current);
    }

    private static PrivacyPolicyVersionDto Map(PrivacyPolicyVersion x) => new()
    {
        Id = x.Id,
        VersionNo = x.VersionNo,
        Title = x.Title,
        ContentHash = x.ContentHash,
        ContentText = x.ContentText,
        PurposesJson = x.PurposesJson,
        PublishedAt = x.PublishedAt,
        IsCurrent = x.IsCurrent
    };
}
