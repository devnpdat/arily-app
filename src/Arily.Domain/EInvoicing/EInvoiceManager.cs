using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Arily.Enums;
using Arily.Sales;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Uow;

namespace Arily.EInvoicing;

/// <summary>
/// Luồng xuất HĐĐT từ đơn bán (bản khung, chưa có nhà cung cấp thật). Gọi provider ngay trong luồng yêu cầu.
/// Khoá phân tán theo đơn: gọi đồng thời cho cùng một đơn chỉ tạo một hoá đơn.
/// Không ghi MST, tên, SĐT của người mua vào log hoặc LastError.
/// </summary>
public class EInvoiceManager : DomainService
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Hoá đơn Pending lâu hơn mức này coi như treo (tiến trình chết giữa chừng) và được worker thử lại.</summary>
    private static readonly TimeSpan StuckPendingAfter = TimeSpan.FromMinutes(5);

    private readonly IRepository<EInvoice, Guid> _repository;
    private readonly IRepository<SalesOrder, Guid> _orderRepository;
    private readonly IRepository<Customer, Guid> _customerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IAbpDistributedLock _distributedLock;
    private readonly EInvoiceProviderResolver _providerResolver;
    private readonly EInvoiceSellerProvider _sellerProvider;

    public EInvoiceManager(
        IRepository<EInvoice, Guid> repository,
        IRepository<SalesOrder, Guid> orderRepository,
        IRepository<Customer, Guid> customerRepository,
        IRepository<Product, Guid> productRepository,
        IAbpDistributedLock distributedLock,
        EInvoiceProviderResolver providerResolver,
        EInvoiceSellerProvider sellerProvider)
    {
        _repository = repository;
        _orderRepository = orderRepository;
        _customerRepository = customerRepository;
        _productRepository = productRepository;
        _distributedLock = distributedLock;
        _providerResolver = providerResolver;
        _sellerProvider = sellerProvider;
    }

    /// <summary>
    /// Tạo hoá đơn cho đơn rồi gọi provider. Đã có hoá đơn chưa huỷ thì trả hoá đơn đó, không tạo mới và không gọi provider.
    /// Provider lỗi thì hoá đơn ở trạng thái Failed (không ném lỗi); thử lại bằng <see cref="RetryAsync"/>.
    /// </summary>
    public async Task<EInvoice> RequestIssueAsync(Guid salesOrderId)
    {
        await AcquireLockAsync(salesOrderId);

        var existing = await FindActiveBySalesOrderAsync(salesOrderId);
        if (existing != null)
            return existing;

        var order = await GetOrderWithDetailsAsync(salesOrderId);
        if (order.Status != SalesOrderStatus.Confirmed
            && order.Status != SalesOrderStatus.Delivered
            && order.Status != SalesOrderStatus.Completed)
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceOrderStatusInvalid);

        var provider = _providerResolver.Resolve();

        // Thiếu tên/MST người bán thì dừng ngay, chưa tạo hoá đơn.
        await _sellerProvider.GetRequiredAsync();

        var customerQuery = await _customerRepository.GetQueryableAsync();
        var customer = await AsyncExecuter.FirstOrDefaultAsync(customerQuery.Where(x => x.Id == order.CustomerId))
            ?? throw new EntityNotFoundException(typeof(Customer), order.CustomerId);

        var lineVat = order.Details.Sum(x => x.VatAmount);
        if (lineVat != order.VatAmount)
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceTotalMismatch);

        // Snapshot: từ đây hoá đơn không phụ thuộc Customer hay SalesOrder nữa.
        var invoice = new EInvoice(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            order.Id,
            await BuildIdempotencyKeyAsync(order.Id),
            provider.Name,
            customer.TaxCode,
            customer.LegalName,
            customer.FullName,
            order.TotalAmount,
            order.DiscountAmount,
            lineVat,
            order.NetAmount);

        await _repository.InsertAsync(invoice, autoSave: true);
        await CallProviderAsync(invoice, provider, order);
        await _repository.UpdateAsync(invoice, autoSave: true);
        return invoice;
    }

    /// <summary>
    /// Thử lại hoá đơn Failed (tối đa <paramref name="maxAttempts"/> lần gọi provider tính cả lần đầu;
    /// mặc định <see cref="EInvoice.MaxAttempts"/>).
    /// </summary>
    public async Task<EInvoice> RetryAsync(Guid id, int? maxAttempts = null)
    {
        var invoice = await _repository.GetAsync(id);
        await AcquireLockAsync(invoice.SalesOrderId);

        // Đọc lại sau khi có khoá: yêu cầu khác có thể đã xử lý xong.
        invoice = await _repository.GetAsync(id);
        if (invoice.Status == EInvoiceStatus.Issued)
            return invoice;
        if (invoice.Status != EInvoiceStatus.Failed && invoice.Status != EInvoiceStatus.Pending)
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceStatusInvalid);
        if (invoice.AttemptCount >= (maxAttempts ?? EInvoice.MaxAttempts))
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceRetryExhausted);

        var provider = _providerResolver.ResolveByName(invoice.Provider);
        var order = await GetOrderWithDetailsAsync(invoice.SalesOrderId);

        // Đơn đã đổi tổng tiền so với snapshot: không gửi provider để khỏi phát hành dòng mới với tổng cũ.
        if (order.TotalAmount != invoice.TotalAmount
            || order.DiscountAmount != invoice.DiscountAmount
            || order.VatAmount != invoice.VatAmount
            || order.NetAmount != invoice.NetAmount)
        {
            await MarkOrderChangedInNewUowAsync(invoice.Id);
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceTotalMismatch);
        }

        await CallProviderAsync(invoice, provider, order);
        await _repository.UpdateAsync(invoice, autoSave: true);
        return invoice;
    }

    /// <summary>
    /// Thử lại các hoá đơn đến hạn của tenant hiện tại (dùng cho worker nền). Mỗi hoá đơn chạy trong UoW riêng qua <see cref="RetryAsync"/>,
    /// nên lỗi một hoá đơn không chặn hoá đơn khác; xung đột đồng thời (khoá bận, concurrency stamp) thì bỏ qua hoá đơn đó.
    /// Chỉ ghi Id hoá đơn và mã lỗi vào log.
    /// </summary>
    public async Task<EInvoiceRetryBatchResult> RetryDueAsync(DateTime now, int maxRetries, int batchSize = 50)
    {
        var result = new EInvoiceRetryBatchResult();
        var uowManager = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>();

        List<Guid> ids;
        using (var uow = uowManager.Begin(requiresNew: true))
        {
            var stuckBefore = now - StuckPendingAfter;
            var query = await _repository.GetQueryableAsync();
            ids = await AsyncExecuter.ToListAsync(
                query.Where(x => x.AttemptCount < maxRetries
                                 && ((x.Status == EInvoiceStatus.Failed
                                      && ((x.NextRetryAt != null && x.NextRetryAt <= now)
                                          || (x.NextRetryAt == null && x.LastError != "ORDER_CHANGED")))
                                     || (x.Status == EInvoiceStatus.Pending && x.CreationTime <= stuckBefore)))
                    .OrderBy(x => x.NextRetryAt ?? x.CreationTime)
                    .Select(x => x.Id)
                    .Take(batchSize));
            await uow.CompleteAsync();
        }

        foreach (var id in ids)
        {
            result.Processed++;
            try
            {
                using var uow = uowManager.Begin(requiresNew: true);
                var invoice = await RetryAsync(id, maxRetries);
                await uow.CompleteAsync();
                if (invoice.Status == EInvoiceStatus.Issued)
                    result.Issued++;
                else
                    result.Failed++;
            }
            catch (AbpDbConcurrencyException)
            {
                result.Skipped++;
                Logger.LogInformation("E-invoice retry skipped (concurrent update): {InvoiceId}", id);
            }
            catch (BusinessException ex) when (ex.Code == ArilyDomainErrorCodes.EInvoiceBusy)
            {
                result.Skipped++;
                Logger.LogInformation("E-invoice retry skipped (busy): {InvoiceId}", id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result.Failed++;
                var code = ex is BusinessException be ? be.Code : ex.GetType().Name;
                Logger.LogWarning("E-invoice retry error: {InvoiceId} {ErrorCode}", id, code);
            }
        }

        return result;
    }

    /// <summary>Huỷ hoá đơn đã Issued, qua đúng provider đã phát hành. Provider lỗi thì hoá đơn giữ nguyên Issued.</summary>
    public async Task<EInvoice> CancelAsync(Guid id, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceCancelReasonRequired);

        var invoice = await _repository.GetAsync(id);
        await AcquireLockAsync(invoice.SalesOrderId);

        invoice = await _repository.GetAsync(id);
        if (invoice.Status != EInvoiceStatus.Issued)
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceNotIssued);

        var provider = _providerResolver.ResolveByName(invoice.Provider);
        try
        {
            await provider.CancelAsync(new EInvoiceCancelRequest
            {
                IdempotencyKey = invoice.IdempotencyKey,
                ProviderInvoiceId = invoice.ProviderInvoiceId,
                InvoiceSeries = invoice.InvoiceSeries,
                InvoiceNo = invoice.InvoiceNo,
                Reason = reason.Trim()
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("E-invoice cancel failed at provider {Provider}: {ErrorType}", provider.Name, ex.GetType().Name);
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceProviderError);
        }

        invoice.MarkCancelled(reason, Clock.Now);
        await _repository.UpdateAsync(invoice, autoSave: true);
        return invoice;
    }

    /// <summary>Ném <see cref="ArilyDomainErrorCodes.SalesOrderHasEInvoice"/> nếu đơn đã có hoá đơn Issued.</summary>
    public async Task EnsureOrderEditableAsync(Guid salesOrderId)
    {
        var query = await _repository.GetQueryableAsync();
        var hasIssued = await AsyncExecuter.AnyAsync(
            query.Where(x => x.SalesOrderId == salesOrderId && x.Status == EInvoiceStatus.Issued));
        if (hasIssued)
            throw new BusinessException(ArilyDomainErrorCodes.SalesOrderHasEInvoice);
    }

    /// <summary>
    /// Khoá tất định "{orderId:N}-{generation}", generation = số hoá đơn Cancelled của đơn (kể cả đã xoá mềm).
    /// Không dùng Id của EInvoice: nếu UoW rollback sau khi provider đã phát hành, lần gọi sau phải gửi đúng khoá cũ.
    /// </summary>
    private async Task<string> BuildIdempotencyKeyAsync(Guid salesOrderId)
    {
        var query = await _repository.GetQueryableAsync();
        int generation;
        using (LazyServiceProvider.LazyGetRequiredService<IDataFilter>().Disable<ISoftDelete>())
        {
            generation = await AsyncExecuter.CountAsync(
                query.Where(x => x.SalesOrderId == salesOrderId && x.Status == EInvoiceStatus.Cancelled));
        }

        return $"{salesOrderId:N}-{generation}";
    }

    private async Task<EInvoice?> FindActiveBySalesOrderAsync(Guid salesOrderId)
    {
        var query = await _repository.GetQueryableAsync();
        return await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.SalesOrderId == salesOrderId && x.Status != EInvoiceStatus.Cancelled));
    }

    /// <summary>Ghi Failed/ORDER_CHANGED trong UoW riêng, vì exception ngay sau đó sẽ rollback UoW hiện tại.</summary>
    private async Task MarkOrderChangedInNewUowAsync(Guid invoiceId)
    {
        var uowManager = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>();
        using var uow = uowManager.Begin(requiresNew: true);
        var invoice = await _repository.GetAsync(invoiceId);
        invoice.MarkFailed("ORDER_CHANGED");
        await _repository.UpdateAsync(invoice, autoSave: true);
        await uow.CompleteAsync();
    }

    private async Task<SalesOrder> GetOrderWithDetailsAsync(Guid salesOrderId)
    {
        var query = await _orderRepository.WithDetailsAsync(x => x.Details);
        var order = await AsyncExecuter.FirstOrDefaultAsync(query.Where(x => x.Id == salesOrderId));
        return order ?? throw new EntityNotFoundException(typeof(SalesOrder), salesOrderId);
    }

    private async Task CallProviderAsync(EInvoice invoice, IEInvoiceProvider provider, SalesOrder order)
    {
        var request = await BuildRequestAsync(invoice, order);
        try
        {
            var result = await provider.IssueAsync(request);
            if (result.Success)
            {
                invoice.MarkIssued(
                    result.ProviderInvoiceId ?? string.Empty,
                    result.InvoiceSeries ?? string.Empty,
                    result.InvoiceNo ?? string.Empty,
                    result.IssuedAt ?? Clock.Now,
                    result.LookupCode);
            }
            else
            {
                // Chỉ lưu mã lỗi: thông điệp của provider có thể chứa dữ liệu người mua.
                invoice.MarkFailed(result.ErrorCode, Clock.Now + EInvoice.RetryBackoff(invoice.AttemptCount + 1));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            invoice.MarkFailed("EXCEPTION:" + ex.GetType().Name, Clock.Now + EInvoice.RetryBackoff(invoice.AttemptCount + 1));
        }

        if (invoice.Status == EInvoiceStatus.Failed)
            Logger.LogWarning("E-invoice {InvoiceId} failed at provider {Provider}, attempt {Attempt}", invoice.Id, provider.Name, invoice.AttemptCount);
    }

    private async Task<EInvoiceIssueRequest> BuildRequestAsync(EInvoice invoice, SalesOrder order)
    {
        var productIds = order.Details.Select(x => x.ProductId).Distinct().ToList();
        var productQuery = await _productRepository.GetQueryableAsync();
        var products = await AsyncExecuter.ToListAsync(
            productQuery.Where(x => productIds.Contains(x.Id)).Select(x => new { x.Id, x.Name }));
        var names = products.ToDictionary(x => x.Id, x => x.Name);

        var lines = order.Details.Select(d => new EInvoiceLine
        {
            ItemName = names.TryGetValue(d.ProductId, out var n) ? n : string.Empty,
            Unit = "kg",
            Quantity = d.QuantityKg,
            UnitPrice = d.UnitPrice,
            LineAmount = d.LineAmount,
            DiscountAmount = d.DiscountAllocated,
            VatRate = EInvoiceVatRate.From(d.VatRate),
            VatAmount = d.VatAmount
        }).ToList();

        return new EInvoiceIssueRequest
        {
            IdempotencyKey = invoice.IdempotencyKey,
            Seller = await _sellerProvider.GetRequiredAsync(),
            Buyer = new EInvoiceParty
            {
                TaxCode = invoice.BuyerTaxCode,
                Name = invoice.BuyerLegalName ?? invoice.BuyerName
            },
            Lines = lines,
            TotalAmount = invoice.TotalAmount,
            DiscountAmount = invoice.DiscountAmount,
            VatAmount = invoice.VatAmount,
            NetAmount = invoice.NetAmount
        };
    }

    /// <summary>Có UoW: giữ khoá tới khi UoW dispose. Không UoW: chỉ kiểm tra rồi nhả (cùng mẫu InventoryManager).</summary>
    private async Task AcquireLockAsync(Guid salesOrderId)
    {
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;
        var key = $"EInvoice:{CurrentTenant.Id}:{salesOrderId}";

        if (uow != null && uow.Items.ContainsKey(key))
            return;

        var handle = await _distributedLock.TryAcquireAsync(key, LockTimeout);
        if (handle == null)
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceBusy);

        if (uow == null)
        {
            await handle.DisposeAsync();
            return;
        }

        uow.Items[key] = handle;
        uow.Disposed += (_, _) => handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
