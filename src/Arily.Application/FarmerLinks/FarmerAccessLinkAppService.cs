using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;

namespace Arily.FarmerLinks;

/// <summary>Quản trị link nông dân. Quyền kiểm tra ở Controller. Không log secret.</summary>
[RemoteService(IsEnabled = false)]
public class FarmerAccessLinkAppService : ArilyAppService, IFarmerAccessLinkAppService
{
    private readonly IRepository<FarmerAccessLink, Guid> _repository;
    private readonly FarmerAccessLinkManager _manager;
    private readonly IConfiguration _configuration;

    public FarmerAccessLinkAppService(
        IRepository<FarmerAccessLink, Guid> repository,
        FarmerAccessLinkManager manager,
        IConfiguration configuration)
    {
        _repository = repository;
        _manager = manager;
        _configuration = configuration;
    }

    public async Task<IssueFarmerAccessLinkResult> IssueAsync(Guid farmerId, IssueFarmerAccessLinkInput input)
    {
        var (link, secret) = await _manager.IssueAsync(farmerId, input.ClientRequestId, input.ValidDays);
        return new IssueFarmerAccessLinkResult
        {
            Id = link.Id,
            TokenPrefix = link.TokenPrefix,
            ExpiresAt = link.ExpiresAt,
            Url = secret == null ? null : BuildUrl(secret)
        };
    }

    public async Task<List<FarmerAccessLinkDto>> GetListAsync(Guid farmerId)
    {
        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.FarmerId == farmerId)
            .OrderByDescending(x => x.CreationTime);
        var items = await AsyncExecuter.ToListAsync(query);
        var now = Clock.Now;
        return items.Select(x => Map(x, now)).ToList();
    }

    public async Task<FarmerAccessLinkDto> RevokeAsync(Guid id, RevokeFarmerAccessLinkInput input)
    {
        var link = await _manager.RevokeAsync(id, input.Reason);
        return Map(link, Clock.Now);
    }

    private string BuildUrl(string secret)
    {
        var baseUrl = _configuration["App:FarmerPortalUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = "/f/";
        return baseUrl.TrimEnd('/') + "/" + secret;
    }

    private static FarmerAccessLinkDto Map(FarmerAccessLink x, DateTime now) => new()
    {
        Id = x.Id,
        FarmerId = x.FarmerId,
        TokenPrefix = x.TokenPrefix,
        Scope = x.Scope,
        ExpiresAt = x.ExpiresAt,
        RevokedAt = x.RevokedAt,
        RevokeReason = x.RevokeReason,
        IssuedByUserId = x.IssuedByUserId,
        AccessCount = x.AccessCount,
        LastAccessAt = x.LastAccessAt,
        CreationTime = x.CreationTime,
        IsActive = !x.IsRevoked && !x.IsExpiredAt(now)
    };
}
