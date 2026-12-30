using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Arily.EInvoicing;
using Arily.Enums;
using Arily.Inventory;
using Arily.Sales.SalesOrders;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Repositories;

namespace Arily.Sales;

[RemoteService(IsEnabled = false)]
public class SalesOrderAppService : ArilyAppService, ISalesOrderAppService
{
    private readonly IRepository<SalesOrder, Guid> _repository;
    private readonly IRepository<Customer, Guid> _customerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<Lot, Guid> _lotRepository;
    private readonly EInvoiceManager _eInvoiceManager;
    private readonly InventoryManager _inventoryManager;
    private readonly IAbpDistributedLock _distributedLock;

    public SalesOrderAppService(
        IRepository<SalesOrder, Guid> repository,
        IRepository<Customer, Guid> customerRepository,
        IRepository<Product, Guid> productRepository,
        IRepository<Lot, Guid> lotRepository,
        EInvoiceManager eInvoiceManager,
        InventoryManager inventoryManager,
        IAbpDistributedLock distributedLock)
    {
        _inventoryManager = inventoryManager;
        _distributedLock = distributedLock;
        _repository = repository;
        _customerRepository = customerRepository;
        _productRepository = productRepository;
        _lotRepository = lotRepository;
        _eInvoiceManager = eInvoiceManager;
    }

    /// <summary>
    /// Kiểm khách hàng, sản phẩm, lô tồn tại trong tenant hiện tại (repository đã lọc theo tenant và xoá mềm)
    /// và lô thuộc đúng sản phẩm. Mỗi loại một truy vấn cho toàn bộ dòng.
    /// </summary>
    private async Task ValidateReferencesAsync(CreateUpdateSalesOrderDto input)
    {
        var customerQuery = await _customerRepository.GetQueryableAsync();
        var customerId = input.CustomerId;
        if (!await AsyncExecuter.AnyAsync(customerQuery.Where(x => x.Id == customerId)))
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderCustomerNotFound);

        var productIds = input.Details.Select(d => d.ProductId).Distinct().ToList();
        var productQuery = await _productRepository.GetQueryableAsync();
        var foundProducts = await AsyncExecuter.ToListAsync(
            productQuery.Where(x => productIds.Contains(x.Id)).Select(x => new { x.Id, x.Status }));
        if (foundProducts.Count != productIds.Count)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderProductNotFound);
        if (foundProducts.Any(x => x.Status != CommonStatus.Active))
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderProductInactive);

        var lotIds = input.Details.Where(d => d.LotId.HasValue).Select(d => d.LotId!.Value).Distinct().ToList();
        if (lotIds.Count == 0) return;

        var lotQuery = await _lotRepository.GetQueryableAsync();
        var lots = await AsyncExecuter.ToListAsync(
            lotQuery.Where(x => lotIds.Contains(x.Id)).Select(x => new { x.Id, x.ProductId, x.Status }));
        var lotInfo = lots.ToDictionary(x => x.Id);

        foreach (var d in input.Details.Where(d => d.LotId.HasValue))
        {
            if (!lotInfo.TryGetValue(d.LotId!.Value, out var lot))
                throw new BusinessException(ArilyDomainErrorCodes.SalesOrderLotNotFound);
            if (lot.ProductId != d.ProductId)
                throw new BusinessException(ArilyDomainErrorCodes.SalesOrderLotProductMismatch);
            if (lot.Status != LotStatus.InStock && lot.Status != LotStatus.PartialSold)
                throw new BusinessException(ArilyDomainErrorCodes.SalesOrderLotNotSellable);
        }
    }

    public async Task<SalesOrderDto> GetAsync(Guid id)
    {
        var entity = await GetWithDetailsAsync(id);
        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }

    private async Task<SalesOrder> GetWithDetailsAsync(Guid id)
    {
        var query = await _repository.WithDetailsAsync(x => x.Details);
        var entity = await AsyncExecuter.FirstOrDefaultAsync(query.Where(x => x.Id == id));
        if (entity == null)
            throw new Volo.Abp.Domain.Entities.EntityNotFoundException(typeof(SalesOrder), id);
        return entity;
    }

    private List<SalesOrderDetail> BuildDetails(SalesOrder order, CreateUpdateSalesOrderDto input)
    {
        if (input.Details == null || input.Details.Count == 0)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderNoDetails);

        return input.Details
            .Select(d => new SalesOrderDetail(
                GuidGenerator.Create(),
                order.TenantId,
                order.Id,
                d.ProductId,
                d.LotId,
                d.QuantityKg,
                d.UnitPrice,
                d.VatRate))
            .ToList();
    }

    public async Task<PagedResultDto<SalesOrderDto>> GetListAsync(GetSalesOrderListInput input)
    {
        var query = await _repository.GetQueryableAsync();

        query = query
            .WhereIf(
                !input.Filter.IsNullOrWhiteSpace(),
                x => x.OrderNo.Contains(input.Filter!)
            )
            .WhereIf(input.CustomerId.HasValue, x => x.CustomerId == input.CustomerId!.Value)
            .WhereIf(input.Status.HasValue, x => x.Status == input.Status!.Value)
            .WhereIf(input.OrderDateFrom.HasValue, x => x.OrderDate >= input.OrderDateFrom!.Value)
            .WhereIf(input.OrderDateTo.HasValue, x => x.OrderDate <= input.OrderDateTo!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);

        var items = await AsyncExecuter.ToListAsync(
            query
                .OrderByDescending(x => x.OrderDate)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<SalesOrderDto>(
            totalCount,
            ObjectMapper.Map<List<SalesOrder>, List<SalesOrderDto>>(items)
        );
    }

    public async Task<SalesOrderDto> CreateAsync(CreateUpdateSalesOrderDto input)
    {
        var orderNo = input.OrderNo;
        if (string.IsNullOrWhiteSpace(orderNo))
        {
            orderNo = await LazyServiceProvider.LazyGetRequiredService<Arily.Documents.DocumentNumberGenerator>()
                .NextAsync("BH", OrderNoExistsAsync);
        }

        var entity = new SalesOrder(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            orderNo,
            input.CustomerId,
            input.OrderDate
        );

        entity.DeliveryDate = input.DeliveryDate;
        entity.PaymentMethod = input.PaymentMethod;
        entity.Note = input.Note;
        var details = BuildDetails(entity, input);
        await ValidateReferencesAsync(input);
        entity.RecalculateFromDetails(details, input.DiscountAmount);

        await _repository.InsertAsync(entity);

        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }

    /// <summary>Kiểm số đơn đã dùng chưa, tính cả bản ghi xoá mềm vì unique index (TenantId, OrderNo) vẫn giữ chúng.</summary>
    private async Task<bool> OrderNoExistsAsync(string orderNo)
    {
        using (DataFilter.Disable<ISoftDelete>())
        {
            var query = await _repository.GetQueryableAsync();
            return await AsyncExecuter.AnyAsync(query.Where(x => x.OrderNo == orderNo));
        }
    }

    public async Task<SalesOrderDto> UpdateAsync(Guid id, CreateUpdateSalesOrderDto input)
    {
        var entity = await GetWithDetailsAsync(id);

        // Kiểm hoá đơn trước kiểm Draft để báo đúng nguyên nhân.
        await _eInvoiceManager.EnsureOrderEditableAsync(id);
        EnsureNotDelivered(entity);

        if (entity.Status != SalesOrderStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderNotDraft);

        // Tính trước khi gán: lỗi dòng/chiết khấu thì không đổi gì trên entity.
        var details = BuildDetails(entity, input);
        await ValidateReferencesAsync(input);
        entity.RecalculateFromDetails(details, input.DiscountAmount);

        if (!string.IsNullOrWhiteSpace(input.OrderNo))
            entity.OrderNo = input.OrderNo;
        entity.CustomerId = input.CustomerId;
        entity.OrderDate = input.OrderDate;
        entity.DeliveryDate = input.DeliveryDate;
        entity.PaymentMethod = input.PaymentMethod;
        entity.Note = input.Note;

        await _repository.UpdateAsync(entity);

        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);

        await _eInvoiceManager.EnsureOrderEditableAsync(id);
        EnsureNotDelivered(entity);

        if (entity.Status != SalesOrderStatus.Draft)
            throw new UserFriendlyException("Chỉ có thể xóa đơn hàng ở trạng thái Draft.");

        await _repository.DeleteAsync(id);
    }

    public async Task<SalesOrderDto> ConfirmAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);

        if (entity.Status != SalesOrderStatus.Draft)
            throw new UserFriendlyException("Chỉ có thể xác nhận đơn ở trạng thái Draft.");

        entity.Status = SalesOrderStatus.Confirmed;

        await _repository.UpdateAsync(entity);

        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }

    /// <summary>
    /// Giao hàng và trừ tồn theo lô. Khoá theo tenant + đơn, giữ tới khi UoW dispose; đơn chỉ được đọc SAU khi có khoá
    /// (DbContext cache entity đã đọc nên không đọc trước khoá) để hai request giao cùng lúc không trừ kho hai lần.
    /// </summary>
    public async Task<SalesOrderDto> DeliverAsync(Guid id)
    {
        await AcquireOrderLockAsync(id);
        var entity = await GetWithDetailsAsync(id);

        if (entity.Status != SalesOrderStatus.Confirmed)
            throw new UserFriendlyException("Chỉ có thể giao hàng đơn ở trạng thái Confirmed.");

        if (entity.StockIssuedAt == null)
        {
            var quantities = entity.Details
                .Where(d => d.LotId.HasValue)
                .GroupBy(d => d.LotId!.Value)
                .ToDictionary(g => g.Key, g => g.Sum(d => d.QuantityKg));

            if (quantities.Count > 0)
            {
                // Kiểm-trước-rồi-trừ, theo thứ tự LotId, nằm trong InventoryManager.
                await _inventoryManager.IssueManyAsync(quantities);
                entity.MarkStockIssued(Clock.Now);
            }
        }

        entity.Status = SalesOrderStatus.Delivered;

        await _repository.UpdateAsync(entity);

        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }

    /// <summary>Cùng mẫu khoá của InventoryManager/EInvoiceManager: giữ tới khi UoW dispose; hết giờ thì báo bận.</summary>
    private async Task AcquireOrderLockAsync(Guid id)
    {
        var uow = CurrentUnitOfWork;
        var key = $"SalesOrder:{CurrentTenant.Id}:{id}";

        if (uow != null && uow.Items.ContainsKey(key))
            return;

        var handle = await _distributedLock.TryAcquireAsync(key, TimeSpan.FromSeconds(10));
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

    private static void EnsureNotDelivered(SalesOrder entity)
    {
        if (entity.Status == SalesOrderStatus.Delivered || entity.Status == SalesOrderStatus.Completed || entity.StockIssuedAt != null)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderAlreadyDelivered);
    }

    public async Task<SalesOrderDto> CompleteAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);

        if (entity.Status != SalesOrderStatus.Delivered)
            throw new UserFriendlyException("Chỉ có thể hoàn thành đơn ở trạng thái Delivered.");

        entity.Status = SalesOrderStatus.Completed;

        await _repository.UpdateAsync(entity);

        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }

    public async Task<SalesOrderDto> CancelAsync(Guid id)
    {
        var entity = await _repository.GetAsync(id);

        // Muốn huỷ đơn thì phải huỷ hoá đơn Issued trước.
        await _eInvoiceManager.EnsureOrderEditableAsync(id);

        if (entity.Status != SalesOrderStatus.Draft && entity.Status != SalesOrderStatus.Confirmed)
            throw new UserFriendlyException("Chỉ có thể hủy đơn ở trạng thái Draft hoặc Confirmed.");

        entity.Status = SalesOrderStatus.Cancelled;

        await _repository.UpdateAsync(entity);

        return ObjectMapper.Map<SalesOrder, SalesOrderDto>(entity);
    }
}
