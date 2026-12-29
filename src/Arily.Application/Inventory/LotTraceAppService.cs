using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Inventory.LotTrace;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;

namespace Arily.Inventory;

/// <summary>Quản trị link truy xuất của lô (P3-01). Quyền kiểm tra ở Controller. Không log token.</summary>
[RemoteService(IsEnabled = false)]
public class LotTraceAppService : ArilyAppService, ILotTraceAppService
{
    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly IRepository<LotTraceLink, Guid> _linkRepository;
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly IConfiguration _configuration;
    private readonly IAbpDistributedLock _distributedLock;

    public LotTraceAppService(
        IRepository<Lot, Guid> lotRepository,
        IRepository<LotTraceLink, Guid> linkRepository,
        IConfiguration configuration,
        IAbpDistributedLock distributedLock)
    {
        _distributedLock = distributedLock;
        _lotRepository = lotRepository;
        _linkRepository = linkRepository;
        _configuration = configuration;
    }

    public async Task<CreateLotTraceLinkResult> CreateAsync(Guid lotId)
    {
        // Repository lọc theo tenant hiện tại: lô của tenant khác coi như không tồn tại.
        var lotQuery = (await _lotRepository.GetQueryableAsync()).Where(x => x.Id == lotId);
        if (!await AsyncExecuter.AnyAsync(lotQuery))
            throw new BusinessException(ArilyDomainErrorCodes.LotTraceLotNotFound);

        await AcquireLockAsync(lotId);
        await RevokeActiveAsync(lotId);

        var token = FarmerAccessLinkManager.GenerateSecret();
        var link = new LotTraceLink(
            GuidGenerator.Create(), CurrentTenant.Id, lotId, FarmerAccessLinkManager.ComputeHash(token));
        try
        {
            await _linkRepository.InsertAsync(link, autoSave: true);
        }
        catch (Exception ex) when (IsActiveLinkUniqueViolation(ex))
        {
            // Hai request đồng thời lọt qua khoá: unique index lọc UX_LotTraceLinks_Tenant_Lot_Active chặn request thua.
            throw new BusinessException(ArilyDomainErrorCodes.LotTraceLinkConflict);
        }

        return new CreateLotTraceLinkResult
        {
            LinkId = link.Id,
            LotId = lotId,
            Token = token,
            Url = BuildUrl(token)
        };
    }

    public async Task RevokeAsync(Guid lotId)
    {
        var lotQuery = (await _lotRepository.GetQueryableAsync()).Where(x => x.Id == lotId);
        if (!await AsyncExecuter.AnyAsync(lotQuery))
            throw new BusinessException(ArilyDomainErrorCodes.LotTraceLotNotFound);

        if (await RevokeActiveAsync(lotId) == 0)
            throw new BusinessException(ArilyDomainErrorCodes.LotTraceLinkNotFound);
    }

    /// <summary>Khoá theo lô để 2 lần tạo đồng thời không cùng sinh link Active (DB còn unique index lọc làm lưới cuối). Có UoW: giữ khoá tới khi UoW dispose, theo mẫu InventoryManager.</summary>
    private async Task AcquireLockAsync(Guid lotId)
    {
        var uow = UnitOfWorkManager.Current;
        var key = $"lot-trace:{lotId}";

        if (uow != null && uow.Items.ContainsKey(key))
            return;

        var handle = await _distributedLock.TryAcquireAsync(key, LockTimeout);
        if (handle == null)
            throw new BusinessException(ArilyDomainErrorCodes.InventoryBusy);

        if (uow == null)
        {
            await handle.DisposeAsync();
            return;
        }

        uow.Items[key] = handle;
        uow.Disposed += (_, _) => handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task<int> RevokeActiveAsync(Guid lotId)
    {
        var query = (await _linkRepository.GetQueryableAsync())
            .Where(x => x.LotId == lotId && x.Status == LotTraceLinkStatus.Active);
        var active = await AsyncExecuter.ToListAsync(query);

        var now = Clock.Now;
        var count = 0;
        foreach (var link in active)
        {
            if (link.Revoke(now))
            {
                await _linkRepository.UpdateAsync(link, autoSave: true);
                count++;
            }
        }
        return count;
    }

    // Application không tham chiếu EF Core (csproj chỉ có Domain + Contracts) nên nhận diện theo tên kiểu trong chuỗi InnerException,
    // cùng cách với FarmerPaymentIntentAppService. Chỉ coi là xung đột khi lỗi là vi phạm unique (tên index, "unique", hoặc SQLSTATE 23505).
    private static bool IsActiveLinkUniqueViolation(Exception ex)
    {
        var isDbUpdate = false;
        var isUnique = false;
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e.GetType().Name == "DbUpdateException")
                isDbUpdate = true;

            var msg = e.Message ?? string.Empty;
            if (msg.Contains("UX_LotTraceLinks_Tenant_Lot_Active", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("unique", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("23505", StringComparison.Ordinal))
                isUnique = true;
        }
        return isDbUpdate && isUnique;
    }

    private string BuildUrl(string token)
    {
        var baseUrl = _configuration["App:LotTraceUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = "/t/";
        return baseUrl.TrimEnd('/') + "/" + token;
    }
}
