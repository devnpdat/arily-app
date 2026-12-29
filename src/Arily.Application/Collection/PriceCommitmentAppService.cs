using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection.PriceCommitments;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Notifications;
using Arily.PriceBoard;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
public class PriceCommitmentAppService : ArilyAppService, IPriceCommitmentAppService
{
    private readonly IRepository<PriceCommitment, Guid> _repository;
    private readonly PriceCommitmentManager _manager;

    private readonly NotificationOutboxEnqueuer _enqueuer;
    private readonly FarmerAccessLinkManager _linkManager;
    private readonly IConfiguration _configuration;

    public PriceCommitmentAppService(
        IRepository<PriceCommitment, Guid> repository,
        PriceCommitmentManager manager,
        NotificationOutboxEnqueuer enqueuer,
        FarmerAccessLinkManager linkManager,
        IConfiguration configuration)
    {
        _repository = repository;
        _manager = manager;
        _enqueuer = enqueuer;
        _linkManager = linkManager;
        _configuration = configuration;
    }

    public async Task<PriceCommitmentDto> GetAsync(Guid id)
        => ToDto(await _repository.GetAsync(id));

    public async Task<PagedResultDto<PriceCommitmentDto>> GetListAsync(GetPriceCommitmentListInput input)
    {
        var query = (await _repository.GetQueryableAsync())
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.ProductId.HasValue, x => x.ProductId == input.ProductId!.Value);

        var today = Today();
        if (input.Status.HasValue)
        {
            var s = input.Status.Value;
            if (s == PriceCommitmentStatus.Expired)
                query = query.Where(x => (x.Status == PriceCommitmentStatus.Draft || x.Status == PriceCommitmentStatus.Sent)
                                         && x.HarvestTo < today);
            else if (s == PriceCommitmentStatus.Draft || s == PriceCommitmentStatus.Sent)
                query = query.Where(x => x.Status == s && x.HarvestTo >= today);
            else
                query = query.Where(x => x.Status == s);
        }

        var total = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime).Skip(input.SkipCount).Take(input.MaxResultCount));

        return new PagedResultDto<PriceCommitmentDto>(total, items.Select(ToDto).ToList());
    }

    public async Task<PriceCommitmentDto> CreateAsync(CreatePriceCommitmentDto input)
    {
        var entity = await _manager.CreateAsync(
            input.FarmerId, input.ProductId, input.GardenId, input.PricePerKg, input.EstimatedKg,
            input.HarvestFrom, input.HarvestTo, input.Note);
        return ToDto(entity);
    }

    public async Task<PriceCommitmentDto> UpdateAsync(Guid id, UpdatePriceCommitmentDto input)
    {
        var entity = await _repository.GetAsync(id);
        // Kiểm tra trạng thái trước để không báo lỗi vườn khi thực ra đã không sửa được.
        if (entity.Status != PriceCommitmentStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentNotDraft);

        await _manager.EnsureGardenBelongsToFarmerAsync(input.GardenId, entity.FarmerId);
        entity.Update(input.GardenId, input.PricePerKg, input.EstimatedKg, input.HarvestFrom, input.HarvestTo, input.Note);
        await _repository.UpdateAsync(entity);
        return ToDto(entity);
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);
        if (entity.Status != PriceCommitmentStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentNotDraft);
        await _repository.DeleteAsync(entity);
    }

    public async Task<PriceCommitmentDto> SendAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);
        entity.Send(Clock.Now, Today());
        await _repository.UpdateAsync(entity);

        // Báo nông dân cùng UoW. Không consent/kênh thì bỏ qua; không để lỗi thông báo chặn nghiệp vụ.
        await _enqueuer.EnqueuePriceCommitmentSentAsync(entity, () => IssuePortalUrlAsync(entity.FarmerId));
        return ToDto(entity);
    }

    /// <summary>Cấp link cổng nông dân (như P1-02b). Không cấp được hoặc URL không tuyệt đối thì trả null (gửi tin không kèm link).</summary>
    private async Task<string?> IssuePortalUrlAsync(Guid farmerId)
    {
        var (_, secret) = await _linkManager.IssueAsync(farmerId, Guid.NewGuid(), null);
        if (secret == null)
            return null;

        var baseUrl = _configuration["App:FarmerPortalUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            return null;
        var url = baseUrl.TrimEnd('/') + "/" + secret;
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;
    }

    public async Task<PriceCommitmentDto> CancelAsync(Guid id, CancelPriceCommitmentDto input)
    {
        var entity = await _repository.GetAsync(id);
        var wasConfirmed = entity.Status == PriceCommitmentStatus.Confirmed;
        entity.Cancel(input.Reason, Clock.Now);
        await _repository.UpdateAsync(entity);
        if (wasConfirmed)
            await _enqueuer.EnqueuePriceCommitmentCancelledAsync(entity, entity.CancelReason);
        return ToDto(entity);
    }

    private DateOnly Today() => PriceBoardManager.ToVnDate(Clock.Now.ToUniversalTime());

    private PriceCommitmentDto ToDto(PriceCommitment entity)
    {
        var dto = ObjectMapper.Map<PriceCommitment, PriceCommitmentDto>(entity);
        dto.EffectiveStatus = entity.GetEffectiveStatus(Today());
        return dto;
    }
}
