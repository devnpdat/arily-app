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
        IRepository<PriceCommitment, Guid> priceCommitmentRepository)
    {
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

        var order = new PurchaseOrder(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.SessionId,
            input.FarmerId,
            input.ProductId,
            input.OrderNo,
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

            var orderDate = Arily.PriceBoard.PriceBoardManager.ToVnDate(dto.PurchaseDate.ToUniversalTime());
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

    /// <summary>P1-05: chỉ cảnh báo, không chặn. Đơn không có hạng nên so với giá niêm yết không hạng.</summary>
    private async Task FillPostedPriceAsync(PurchaseOrderDto dto)
    {
        var posted = await _priceBoardManager.GetReferencePriceAsync(dto.ProductId, null, dto.PurchaseDate);
        dto.PostedPricePerKg = posted;
        dto.BelowPostedPrice = posted.HasValue && dto.UnitPrice < posted.Value * (1 - BelowPostedPriceRatio);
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
