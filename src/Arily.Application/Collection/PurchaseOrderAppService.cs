using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection.PurchaseOrders;
using Arily.Enums;
using Arily.Finance;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
public class PurchaseOrderAppService : ArilyAppService, IPurchaseOrderAppService
{
    private readonly IRepository<PurchaseOrder, Guid> _purchaseOrderRepository;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<PurchaseAdvance, Guid> _advanceRepository;
    private readonly IRepository<FarmerPayment, Guid> _paymentRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly Arily.Disputes.DisputeManager _disputeManager;
    private readonly Arily.PriceBoard.PriceBoardManager _priceBoardManager;
    private readonly Arily.Inventory.InventoryManager _inventoryManager;
    private readonly IRepository<Arily.Crm.FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<PriceCommitment, Guid> _priceCommitmentRepository;
    private readonly IRepository<PurchaseOrderDetail, Guid> _detailRepository;
    private readonly IRepository<Arily.Catalog.ProductGrade, Guid> _productGradeRepository;

    /// <summary>Ngưỡng cảnh báo: UnitPrice thấp hơn giá niêm yết quá 5%.</summary>
    private const decimal BelowPostedPriceRatio = 0.05m;

    public PurchaseOrderAppService(
        IRepository<PurchaseOrder, Guid> purchaseOrderRepository,
        IRepository<CollectionSession, Guid> sessionRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IRepository<PurchaseAdvance, Guid> advanceRepository,
        IRepository<FarmerPayment, Guid> paymentRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        Arily.Disputes.DisputeManager disputeManager,
        Arily.PriceBoard.PriceBoardManager priceBoardManager,
        Arily.Inventory.InventoryManager inventoryManager,
        IRepository<Arily.Crm.FarmerGarden, Guid> gardenRepository,
        IRepository<PriceCommitment, Guid> priceCommitmentRepository,
        IRepository<PurchaseOrderDetail, Guid> detailRepository,
        IRepository<Arily.Catalog.ProductGrade, Guid> productGradeRepository)
    {
        _detailRepository = detailRepository;
        _productGradeRepository = productGradeRepository;
        _priceCommitmentRepository = priceCommitmentRepository;
        _inventoryManager = inventoryManager;
        _gardenRepository = gardenRepository;
        _disputeManager = disputeManager;
        _priceBoardManager = priceBoardManager;
        _purchaseOrderRepository = purchaseOrderRepository;
        _sessionRepository = sessionRepository;
        _ticketRepository = ticketRepository;
        _advanceRepository = advanceRepository;
        _paymentRepository = paymentRepository;
        _debtLedgerManager = debtLedgerManager;
    }

    public async Task<PurchaseOrderDto> ConfirmAsync(Guid id)
    {
        var order = await LockAndGetOrderAsync(id);
        order.Confirm();
        await _purchaseOrderRepository.UpdateAsync(order);
        return ObjectMapper.Map<PurchaseOrder, PurchaseOrderDto>(order);
    }

    public async Task<PurchaseOrderDto> CompleteAsync(Guid id)
    {
        var order = await LockAndGetOrderAsync(id);
        order.Complete();
        await _purchaseOrderRepository.UpdateAsync(order, autoSave: true);
        // Cùng UoW: lỗi tạo lô (vd chưa có kho) thì hoàn tất đơn cũng rollback.
        await _inventoryManager.ReceiveFromPurchaseOrderAsync(order);
        return ObjectMapper.Map<PurchaseOrder, PurchaseOrderDto>(order);
    }

    public async Task<PurchaseOrderDto> CancelAsync(Guid id, CancelPurchaseOrderDto input)
    {
        var order = await LockAndGetOrderAsync(id);

        // Kiểm tra chứng từ TRƯỚC khi đổi trạng thái: entity đang được track, đổi rồi mới ném lỗi thì
        // trạng thái Cancelled còn nằm trong DbContext. Đơn không ở Draft/Confirmed thì để Cancel() báo lỗi chuyển trạng thái.
        if ((order.Status == PurchaseOrderStatus.Draft || order.Status == PurchaseOrderStatus.Confirmed)
            && await HasLiveDocumentsAsync(order.Id))
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderHasDocuments);

        order.Cancel(input.Reason, Clock.Now);

        await _purchaseOrderRepository.UpdateAsync(order);
        return ObjectMapper.Map<PurchaseOrder, PurchaseOrderDto>(order);
    }

    /// <summary>Lấy FarmerId → khoá nông dân (cùng khoá với tạo/xoá chứng từ) → mới đọc đơn.</summary>
    private async Task<PurchaseOrder> LockAndGetOrderAsync(Guid id)
    {
        var farmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_purchaseOrderRepository, AsyncExecuter, id);
        if (farmerId == null)
            throw new Volo.Abp.Domain.Entities.EntityNotFoundException(typeof(PurchaseOrder), id);

        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId.Value);
        return await _purchaseOrderRepository.GetAsync(id);
    }

    /// <summary>Còn phiếu cân / tạm ứng / thanh toán chưa xoá (soft-delete filter của ABP đã loại bản ghi đã xoá).</summary>
    private async Task<bool> HasLiveDocumentsAsync(Guid orderId)
    {
        var tickets = await _ticketRepository.GetQueryableAsync();
        if (await AsyncExecuter.AnyAsync(tickets.Where(x => x.PurchaseOrderId == orderId)))
            return true;

        var advances = await _advanceRepository.GetQueryableAsync();
        if (await AsyncExecuter.AnyAsync(advances.Where(x => x.PurchaseOrderId == orderId)))
            return true;

        var payments = await _paymentRepository.GetQueryableAsync();
        return await AsyncExecuter.AnyAsync(payments.Where(x => x.PurchaseOrderId == orderId));
    }

    public async Task<PurchaseOrderDto> GetAsync(Guid id)
    {
        var order = await _purchaseOrderRepository.GetAsync(id);
        var dto = ObjectMapper.Map<PurchaseOrder, PurchaseOrderDto>(order);
        await FillOpenDisputeCountAsync(new List<PurchaseOrderDto> { dto });
        await FillPostedPriceAsync(dto);
        await FillCommittedPriceAsync(new List<PurchaseOrderDto> { dto });
        return dto;
    }

    /// <summary>Gắn số khiếu nại chưa Resolved/Withdrawn cho từng đơn (không chặn Complete).</summary>
    private async Task FillOpenDisputeCountAsync(List<PurchaseOrderDto> dtos)
    {
        var counts = await _disputeManager.CountOpenByOrderAsync(dtos.Select(x => x.Id).ToList());
        foreach (var dto in dtos)
            dto.OpenDisputeCount = counts.TryGetValue(dto.Id, out var c) ? c : 0;
    }

    public async Task<PagedResultDto<PurchaseOrderDto>> GetListAsync(GetPurchaseOrderListInput input)
    {
        var query = await _purchaseOrderRepository.GetQueryableAsync();

        query = query
            .WhereIf(input.SessionId.HasValue, x => x.SessionId == input.SessionId!.Value)
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);

        var orders = await AsyncExecuter.ToListAsync(
            query
                .OrderByDescending(x => x.PurchaseDate)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        var dtos = ObjectMapper.Map<List<PurchaseOrder>, List<PurchaseOrderDto>>(orders);
        await FillOpenDisputeCountAsync(dtos);
        await FillPostedPriceAsync(dtos);
        await FillCommittedPriceAsync(dtos);
        return new PagedResultDto<PurchaseOrderDto>(totalCount, dtos);
    }

    public async Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderDto input)
    {
        var session = await _sessionRepository.GetAsync(input.SessionId);

        if (session.Status != CollectionSessionStatus.Open)
            throw new UserFriendlyException("Chỉ có thể tạo đơn mua trong phiên đang mở.");

        if (input.GardenId.HasValue)
        {
            // Repository đã lọc theo tenant hiện tại và bỏ bản ghi đã xoá.
            var gardenQuery = (await _gardenRepository.GetQueryableAsync())
                .Where(x => x.Id == input.GardenId.Value && x.FarmerId == input.FarmerId);
            if (!await AsyncExecuter.AnyAsync(gardenQuery))
                throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderGardenMismatch);
        }

        var orderNo = input.OrderNo;
        if (string.IsNullOrWhiteSpace(orderNo))
        {
            orderNo = await LazyServiceProvider.LazyGetRequiredService<Arily.Documents.DocumentNumberGenerator>()
                .NextAsync("PM", OrderNoExistsAsync);
        }

        var order = new PurchaseOrder(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.SessionId,
            input.FarmerId,
            input.ProductId,
            orderNo,
            input.PurchaseDate
        );

        order.GardenId = input.GardenId;
        order.ExpectedQuantityKg = input.ExpectedQuantityKg;
        order.UnitPrice = input.UnitPrice;
        // GrossAmount là setter public: làm tròn VND tại chỗ gán.
        order.GrossAmount = VndMoney.Round(input.ExpectedQuantityKg * input.UnitPrice);
        order.Note = input.Note;

        await _purchaseOrderRepository.InsertAsync(order);

        var dto = ObjectMapper.Map<PurchaseOrder, PurchaseOrderDto>(order);
        await FillPostedPriceAsync(dto);
        await FillCommittedPriceAsync(new List<PurchaseOrderDto> { dto });
        return dto;
    }

    /// <summary>Kiểm số đơn đã dùng chưa, tính cả bản ghi xoá mềm vì unique index (TenantId, OrderNo) vẫn giữ chúng.</summary>
    private async Task<bool> OrderNoExistsAsync(string orderNo)
    {
        using (DataFilter.Disable<ISoftDelete>())
        {
            var query = await _purchaseOrderRepository.GetQueryableAsync();
            return await AsyncExecuter.AnyAsync(query.Where(x => x.OrderNo == orderNo));
        }
    }

    /// <summary>
    /// P3-04: chỉ cảnh báo, không chặn. Đơn thấp hơn giá hẹn đã xác nhận (cùng nông dân + sản phẩm, ngày đơn giờ VN
    /// trong khoảng thu hoạch) thì bật BelowCommittedPrice. Nhiều giá hẹn khớp thì lấy giá hẹn cao nhất mà đơn đang thấp hơn.
    /// </summary>
    private async Task FillCommittedPriceAsync(List<PurchaseOrderDto> dtos)
    {
        if (dtos.Count == 0)
            return;

        var farmerIds = dtos.Select(x => x.FarmerId).Distinct().ToList();
        var query = (await _priceCommitmentRepository.GetQueryableAsync())
            .Where(x => x.Status == PriceCommitmentStatus.Confirmed && farmerIds.Contains(x.FarmerId));
        var commitments = await AsyncExecuter.ToListAsync(query);

        foreach (var dto in dtos)
        {
            dto.BelowCommittedPrice = false;
            dto.PriceCommitmentId = null;

            var orderDate = Arily.PriceBoard.PriceBoardManager.ToVnDate(dto.PurchaseDate);
            var hit = commitments
                .Where(c => c.FarmerId == dto.FarmerId && c.ProductId == dto.ProductId
                            && c.IsBelowCommittedPrice(orderDate, dto.UnitPrice))
                .OrderByDescending(c => c.PricePerKg)
                .FirstOrDefault();
            if (hit != null)
            {
                dto.BelowCommittedPrice = true;
                dto.PriceCommitmentId = hit.Id;
            }
        }
    }

    private Task FillPostedPriceAsync(PurchaseOrderDto dto) => FillPostedPriceAsync(new List<PurchaseOrderDto> { dto });

    /// <summary>
    /// P1-05/P1-05b: chỉ cảnh báo, không chặn. Dòng chi tiết có hạng mà bảng giá có dòng đúng hạng đó
    /// (khớp tên hạng của dòng, hoặc tên/mã ProductGrade theo GradeId, không phân biệt hoa thường) thì so với giá hạng;
    /// ngược lại so với giá chung của sản phẩm (hạng rỗng). Đơn chưa có dòng chi tiết so UnitPrice với giá chung.
    /// Cờ = có ít nhất một dòng thấp hơn giá tham chiếu quá 5%. Batch theo trang: không N+1.
    /// </summary>
    private async Task FillPostedPriceAsync(List<PurchaseOrderDto> dtos)
    {
        if (dtos.Count == 0)
            return;

        var orderIds = dtos.Select(x => x.Id).ToList();
        var detailQuery = (await _detailRepository.GetQueryableAsync()).Where(d => orderIds.Contains(d.PurchaseOrderId));
        var detailsByOrder = (await AsyncExecuter.ToListAsync(detailQuery))
            .GroupBy(d => d.PurchaseOrderId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var gradeIds = detailsByOrder.Values.SelectMany(x => x).Where(d => d.GradeId.HasValue)
            .Select(d => d.GradeId!.Value).Distinct().ToList();
        var gradeNames = new Dictionary<Guid, string?[]>();
        if (gradeIds.Count > 0)
        {
            var gq = (await _productGradeRepository.GetQueryableAsync()).Where(g => gradeIds.Contains(g.Id));
            gradeNames = (await AsyncExecuter.ToListAsync(gq)).ToDictionary(g => g.Id, g => new[] { g.Name, g.Code });
        }

        var productIds = dtos.Select(x => x.ProductId).Distinct().ToList();
        var dates = dtos.Select(x => Arily.PriceBoard.PriceBoardManager.ToVnDate(x.PurchaseDate))
            .Distinct().ToList();
        var prices = await _priceBoardManager.GetReferencePricesAsync(productIds, dates);

        foreach (var dto in dtos)
        {
            var date = Arily.PriceBoard.PriceBoardManager.ToVnDate(dto.PurchaseDate);
            decimal? generic = prices.TryGetValue((dto.ProductId, date, string.Empty), out var gp) ? gp : null;

            // (đơn giá, giá tham chiếu) của từng dòng cần so.
            var lines = new List<(decimal Unit, decimal? Reference)>();
            if (detailsByOrder.TryGetValue(dto.Id, out var details) && details.Count > 0)
            {
                foreach (var d in details)
                {
                    var candidates = new List<string?> { d.GradeName };
                    if (d.GradeId.HasValue && gradeNames.TryGetValue(d.GradeId.Value, out var names))
                        candidates.AddRange(names);

                    decimal? gradePrice = null;
                    foreach (var c in candidates)
                    {
                        var key = Arily.PriceBoard.PriceBoardEntry.NormalizeGrade(c);
                        if (key.Length == 0)
                            continue;
                        var hit = prices.FirstOrDefault(p => p.Key.ProductId == dto.ProductId && p.Key.Date == date
                            && string.Equals(p.Key.Grade, key, StringComparison.OrdinalIgnoreCase));
                        if (hit.Key.Grade != null)
                        {
                            gradePrice = hit.Value;
                            break;
                        }
                    }

                    lines.Add((d.UnitPrice, gradePrice ?? generic));
                }
            }
            else
            {
                lines.Add((dto.UnitPrice, generic));
            }

            decimal? posted = lines[0].Reference ?? generic;
            var below = false;
            foreach (var (unit, reference) in lines)
            {
                if (reference.HasValue && unit < reference.Value * (1 - BelowPostedPriceRatio))
                {
                    below = true;
                    posted = reference;
                    break;
                }
            }

            dto.PostedPricePerKg = posted;
            dto.BelowPostedPrice = below;
        }
    }

    public async Task DeleteAsync(Guid id)
    {
        var order = await LockAndGetOrderAsync(id);

        if (order.Status != PurchaseOrderStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderNotDraft);

        if (await HasLiveDocumentsAsync(order.Id))
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderHasDocuments);

        await _purchaseOrderRepository.DeleteAsync(order);
    }
}
