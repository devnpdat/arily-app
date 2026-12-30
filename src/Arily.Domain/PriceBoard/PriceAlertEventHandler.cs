using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Arily.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Arily.PriceBoard;

public class PriceAlertOptions
{
    /// <summary>Số tin báo giá tối đa xếp hàng cho mỗi lần đăng giá.</summary>
    public int MaxFarmersPerPublish { get; set; } = 500;

    /// <summary>Nông dân có đơn mua sản phẩm trong N ngày gần nhất (theo giờ Việt Nam) mới nhận tin.</summary>
    public int LookbackDays { get; set; } = 90;
}

/// <summary>
/// Báo giá cho nông dân sau khi thương lái đăng giá (P1-05b).
/// Thời điểm chạy: PriceBoardManager gọi ILocalEventBus.PublishAsync với mặc định onUnitOfWorkComplete = true,
/// nên khi đang trong UoW của request, ABP chỉ gọi handler SAU KHI UoW đó commit thành công. Lỗi ở đây
/// (hoặc rollback của UoW gốc) vì vậy không làm hỏng việc đăng giá. Handler mở UoW riêng (requiresNew)
/// để outbox được commit độc lập, và bắt mọi lỗi, không ném lại.
/// Chỉ lần đăng ĐẦU của khoá (SupersedesId == null) mới gửi; sửa giá sau đó không gửi lại.
/// Mỗi (sản phẩm, ngày VN, nông dân) có tối đa 1 tin nhờ khoá idempotency của outbox.
/// </summary>
public class PriceAlertEventHandler : ILocalEventHandler<PriceBoardPublishedEto>, ITransientDependency
{
    private readonly IUnitOfWorkManager _uowManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly NotificationOutboxEnqueuer _enqueuer;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly PriceAlertOptions _options;
    private readonly Volo.Abp.Timing.IClock _clock;
    private readonly ILogger<PriceAlertEventHandler> _logger;

    private const int FarmerChunkSize = 100;

    public PriceAlertEventHandler(
        IUnitOfWorkManager uowManager,
        ICurrentTenant currentTenant,
        NotificationOutboxEnqueuer enqueuer,
        IRepository<PurchaseOrder, Guid> orderRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<Product, Guid> productRepository,
        IAsyncQueryableExecuter executer,
        IOptions<PriceAlertOptions> options,
        Volo.Abp.Timing.IClock clock,
        ILogger<PriceAlertEventHandler> logger)
    {
        _uowManager = uowManager;
        _currentTenant = currentTenant;
        _enqueuer = enqueuer;
        _orderRepository = orderRepository;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _executer = executer;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    public async Task HandleEventAsync(PriceBoardPublishedEto eventData)
    {
        if (eventData.SupersedesId != null)
            return;

        try
        {
            // Handler chạy cùng ngữ cảnh async với request nên tenant hiện tại thường đã đúng (giữ cả tên tenant).
            var keepContext = _currentTenant.Id == eventData.TenantId;
            using (_currentTenant.Change(eventData.TenantId, keepContext ? _currentTenant.Name : null))
            using (var uow = _uowManager.Begin(requiresNew: true, isTransactional: true))
            {
                await ProcessAsync(eventData);
                await uow.CompleteAsync();
            }
        }
        catch (Exception ex)
        {
            // Không ném lại: báo giá hỏng không được làm hỏng việc đăng giá. Chỉ log loại lỗi, không log dữ liệu nông dân.
            _logger.LogError(ex, "PriceAlert: lỗi khi xếp tin báo giá cho sản phẩm {ProductId}", eventData.ProductId);
        }
    }

    private async Task ProcessAsync(PriceBoardPublishedEto eto)
    {
        var setting = await _enqueuer.GetSettingAsync();
        if (setting == null || !setting.IsEnabled || !setting.PriceAlertEnabled)
            return;

        var product = await _productRepository.FindAsync(eto.ProductId);
        if (product == null)
            return;

        var cutoffUtc = VnDayStartUtc(PriceBoardManager.ToVnDate(_clock.Now.ToUniversalTime()).AddDays(-_options.LookbackDays));

        var orderQuery = (await _orderRepository.GetQueryableAsync())
            .Where(x => x.ProductId == eto.ProductId
                        && x.PurchaseDate >= cutoffUtc
                        && x.Status != PurchaseOrderStatus.Cancelled)
            .Select(x => x.FarmerId);
        var farmerQuery = (await _farmerRepository.GetQueryableAsync())
            .Where(x => x.Status == FarmerStatus.Active && !x.IsAnonymized && orderQuery.Contains(x.Id))
            .Select(x => x.Id)
            .OrderBy(x => x);
        var candidateIds = await _executer.ToListAsync(farmerQuery);
        if (candidateIds.Count == 0)
            return;

        var max = Math.Max(1, _options.MaxFarmersPerPublish);
        var model = new PriceAlertMessageModel(
            string.IsNullOrWhiteSpace(_currentTenant.Name) ? "Thương lái" : _currentTenant.Name!,
            product.Name,
            eto.Grade ?? string.Empty,
            eto.UnitPricePerKg,
            eto.EffectiveDate);

        var enqueued = 0;
        foreach (var chunk in candidateIds.Chunk(FarmerChunkSize))
        {
            if (enqueued >= max)
                break;

            var ids = chunk.ToList();
            var farmers = await _executer.ToListAsync(
                (await _farmerRepository.GetQueryableAsync()).Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id));

            foreach (var farmer in farmers)
            {
                if (enqueued >= max)
                    break;

                var status = await _enqueuer.EnqueuePriceAlertAsync(setting, farmer, eto.ProductId, eto.EffectiveDate, model);
                if (status == PriceAlertEnqueueStatus.Enqueued)
                    enqueued++;
            }
        }

        if (enqueued >= max && candidateIds.Count > max)
        {
            _logger.LogWarning(
                "PriceAlert: vượt giới hạn {Max} tin cho sản phẩm {ProductId}, có {Total} nông dân đủ điều kiện, phần còn lại bị bỏ qua",
                max, eto.ProductId, candidateIds.Count);
        }
    }

    /// <summary>00:00 giờ VN của ngày <paramref name="vnDate"/>, tính theo UTC.</summary>
    private static DateTime VnDayStartUtc(DateOnly vnDate)
        => DateTime.SpecifyKind(vnDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddHours(-7);
}
