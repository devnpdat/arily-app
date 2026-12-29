using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Arily.Consents;

public interface IConsentAppService : IApplicationService
{
    Task<List<ConsentDto>> GetListAsync(Guid farmerId);

    Task<ConsentDto> GrantAsync(Guid farmerId, GrantConsentInput input);

    Task<ConsentDto> RevokeAsync(Guid farmerId, Guid id, RevokeConsentInput input);
}

public interface IPrivacyPolicyAppService : IApplicationService
{
    Task<PrivacyPolicyVersionDto> CreateAsync(CreatePrivacyPolicyVersionInput input);

    Task<PrivacyPolicyVersionDto> ActivateAsync(Guid id);

    /// <summary>Trả null nếu tenant chưa có bản hiện hành.</summary>
    Task<PrivacyPolicyVersionDto?> GetCurrentAsync();
}
