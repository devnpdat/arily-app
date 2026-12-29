using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Notifications;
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
    private readonly NotificationOutboxEnqueuer _enqueuer;

    public FarmerAccessLinkAppService(
        IRepository<FarmerAccessLink, Guid> repository,
        FarmerAccessLinkManager manager,
        IConfiguration configuration,
        NotificationOutboxEnqueuer enqueuer)
    {
        _repository = repository;
        _manager = manager;
        _configuration = configuration;
        _enqueuer = enqueuer;
    }

    public async Task<IssueFarmerAccessLinkResult> IssueAsync(Guid farmerId, IssueFarmerAccessLinkInput input)
    {
        var (link, secret) = await _manager.IssueAsync(farmerId, input.ClientRequestId, input.ValidDays);
        var url = secret == null ? null : BuildUrl(secret);
        var result = new IssueFarmerAccessLinkResult
        {
            Id = link.Id,
            TokenPrefix = link.TokenPrefix,
            ExpiresAt = link.ExpiresAt,
            Url = url
        };

        if (input.SendToFarmer)
        {
            // Cùng UoW với việc cấp link: lỗi ở đây thì link cũng rollback, không để link "mồ côi" chưa gửi.
            if (url == null)
                result.SendStatus = DebtLinkEnqueueStatus.TokenNotAvailable;
            else if (!IsAbsoluteHttpUrl(url))
                result.SendStatus = DebtLinkEnqueueStatus.LinkBaseUrlNotConfigured;
            else
                result.SendStatus = (await _enqueuer.EnqueueDebtLinkAsync(farmerId, link.Id, url, link.ExpiresAt)).Status;
        }

        return result;
    }

    private static bool IsAbsoluteHttpUrl(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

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
