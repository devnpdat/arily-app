using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Crm;
using Arily.EInvoicing;
using Arily.Enums;
using Arily.Sales.SalesOrders;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class EInvoiceTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ISalesOrderAppService _orders;
    private readonly EInvoiceManager _manager;
    private readonly FakeEInvoiceProvider _fake;
    private readonly IRepository<Product, Guid> _products;
    private readonly IRepository<Customer, Guid> _customers;
    private readonly IRepository<EInvoice, Guid> _invoices;
    private readonly ICurrentTenant _currentTenant;

    public EInvoiceTests()
    {
        _orders = GetRequiredService<ISalesOrderAppService>();
        _manager = GetRequiredService<EInvoiceManager>();
        _fake = GetRequiredService<FakeEInvoiceProvider>();
        _products = GetRequiredService<IRepository<Product, Guid>>();
        _customers = GetRequiredService<IRepository<Customer, Guid>>();
        _invoices = GetRequiredService<IRepository<EInvoice, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _fake.Reset();
    }

    private async Task<Guid> SeedProductAsync(string code)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _products.InsertAsync(new Product(id, null, Guid.NewGuid(), Guid.NewGuid(), code, "Sầu riêng " + code), autoSave: true);
        });
        return id;
    }

    private async Task<Guid> SeedCustomerAsync(string code, string? taxCode)
    {
        var id = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            var c = new Customer(id, null, code, "Khách " + code) { LegalName = "Công ty " + code };
            c.SetTaxCode(taxCode);
            await _customers.InsertAsync(c, autoSave: true);
        });
        return id;
    }

    private static CreateUpdateSalesOrderDetailDto Line(Guid productId, decimal qty, decimal price, decimal? vat) => new()
    {
        ProductId = productId,
        QuantityKg = qty,
        UnitPrice = price,
        VatRate = vat
    };

    private static CreateUpdateSalesOrderDto NewInput(string orderNo, Guid customerId, decimal discount, params CreateUpdateSalesOrderDetailDto[] lines) => new()
    {
        OrderNo = orderNo,
        CustomerId = customerId,
        OrderDate = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc),
        DiscountAmount = discount,
        Details = new List<CreateUpdateSalesOrderDetailDto>(lines)
    };

    private async Task<SalesOrderDto> CreateConfirmedOrderAsync(string orderNo, Guid? customerId = null, decimal discount = 0m)
    {
        // Phát hành hoá đơn cần tên và MST người bán.
        var settings = GetRequiredService<ISettingManager>();
        await settings.SetGlobalAsync(Arily.Settings.ArilySettings.EInvoiceSellerName, "Cong ty ban hang");
        await settings.SetGlobalAsync(Arily.Settings.ArilySettings.EInvoiceSellerTaxCode, "0301234567");

        var p = await SeedProductAsync("P-" + orderNo);
        var order = await _orders.CreateAsync(NewInput(
            orderNo,
            customerId ?? ArilyCrmTestDataSeedContributor.CustomerVuaId,
            discount,
            Line(p, 10m, 20_000m, 5m),
            Line(p, 5m, 15_000m, null)));
        return await _orders.ConfirmAsync(order.Id);
    }

    private async Task<EInvoice> IssueAsync(Guid orderId)
    {
        EInvoice? result = null;
        await WithUnitOfWorkAsync(async () => { result = await _manager.RequestIssueAsync(orderId); });
        return result!;
    }

    private async Task<EInvoice> LoadAsync(Guid id)
    {
        EInvoice? result = null;
        await WithUnitOfWorkAsync(async () => { result = await _invoices.GetAsync(id); });
        return result!;
    }

    [Fact]
    public async Task RequestIssue_Should_Issue_And_Send_Matching_Totals_And_Tax_Mapping()
    {
        var order = await CreateConfirmedOrderAsync("EI-1", discount: 5_000m);

        var invoice = await IssueAsync(order.Id);

        invoice.Status.ShouldBe(EInvoiceStatus.Issued);
        invoice.InvoiceNo.ShouldNotBeNullOrEmpty();
        invoice.InvoiceSeries.ShouldNotBeNullOrEmpty();
        invoice.IssuedAt.ShouldNotBeNull();
        invoice.LastError.ShouldBeNull();
        invoice.TotalAmount.ShouldBe(order.TotalAmount);
        invoice.DiscountAmount.ShouldBe(order.DiscountAmount);
        invoice.VatAmount.ShouldBe(order.VatAmount);
        invoice.NetAmount.ShouldBe(order.NetAmount);

        var request = _fake.IssueRequests.ShouldHaveSingleItem();
        request.IdempotencyKey.ShouldBe($"{order.Id:N}-0");
        invoice.IdempotencyKey.ShouldBe(request.IdempotencyKey);
        request.TotalAmount.ShouldBe(order.TotalAmount);
        request.DiscountAmount.ShouldBe(order.DiscountAmount);
        request.VatAmount.ShouldBe(order.VatAmount);
        request.NetAmount.ShouldBe(order.NetAmount);
        request.Lines.Count.ShouldBe(2);
        request.Lines.ShouldAllBe(l => l.Unit == "kg");
        request.Lines.Select(l => l.VatRate).OrderBy(x => x).ToArray().ShouldBe(new[] { "5%", "KCT" });
        request.Lines.Single(l => l.VatRate == "KCT").VatAmount.ShouldBe(0m);
        request.Lines.Sum(l => l.VatAmount).ShouldBe(order.VatAmount);
        request.Lines.Sum(l => l.DiscountAmount).ShouldBe(order.DiscountAmount);
        request.Lines.Sum(l => l.LineAmount).ShouldBe(order.TotalAmount);
    }

    [Fact]
    public async Task RequestIssue_Twice_Should_Return_Same_Invoice_And_Call_Provider_Once()
    {
        var order = await CreateConfirmedOrderAsync("EI-2");

        var first = await IssueAsync(order.Id);
        var second = await IssueAsync(order.Id);

        second.Id.ShouldBe(first.Id);
        _fake.IssueRequests.Count.ShouldBe(1);
        await WithUnitOfWorkAsync(async () =>
        {
            (await _invoices.CountAsync(x => x.SalesOrderId == order.Id)).ShouldBe(1);
        });
    }

    [Fact]
    public async Task RequestIssue_For_Draft_Order_Should_Throw()
    {
        var p = await SeedProductAsync("P-EI-3");
        var draft = await _orders.CreateAsync(NewInput(
            "EI-3", ArilyCrmTestDataSeedContributor.CustomerVuaId, 0m, Line(p, 1m, 10_000m, 5m)));

        var ex = await Should.ThrowAsync<BusinessException>(() => IssueAsync(draft.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceOrderStatusInvalid);
        _fake.IssueRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Provider_Failure_Should_Mark_Failed_Then_Retry_Should_Issue()
    {
        var order = await CreateConfirmedOrderAsync("EI-4");
        _fake.FailNext(1);

        var failed = await IssueAsync(order.Id);

        failed.Status.ShouldBe(EInvoiceStatus.Failed);
        failed.AttemptCount.ShouldBe(1);
        failed.LastError.ShouldBe("FAKE_ERROR");
        failed.LastError!.Length.ShouldBeLessThanOrEqualTo(EInvoice.LastErrorMaxLength);

        EInvoice? retried = null;
        await WithUnitOfWorkAsync(async () => { retried = await _manager.RetryAsync(failed.Id); });

        retried!.Id.ShouldBe(failed.Id);
        retried.Status.ShouldBe(EInvoiceStatus.Issued);
        retried.LastError.ShouldBeNull();
        _fake.IssueRequests.Count.ShouldBe(2);
        _fake.IssueRequests.Select(x => x.IdempotencyKey).Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public async Task Retry_Should_Stop_After_Max_Attempts()
    {
        var order = await CreateConfirmedOrderAsync("EI-5");
        _fake.FailNext(100);

        var invoice = await IssueAsync(order.Id);
        for (var i = 1; i < EInvoice.MaxAttempts; i++)
        {
            await WithUnitOfWorkAsync(async () => { invoice = await _manager.RetryAsync(invoice.Id); });
        }

        invoice.Status.ShouldBe(EInvoiceStatus.Failed);
        invoice.AttemptCount.ShouldBe(EInvoice.MaxAttempts);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () => { await _manager.RetryAsync(invoice.Id); }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceRetryExhausted);
        _fake.IssueRequests.Count.ShouldBe(EInvoice.MaxAttempts);
    }

    [Fact]
    public async Task Update_And_Delete_Order_After_Issued_Should_Throw()
    {
        var order = await CreateConfirmedOrderAsync("EI-6");
        await IssueAsync(order.Id);

        var p = await SeedProductAsync("P-EI-6B");
        var update = NewInput("EI-6", ArilyCrmTestDataSeedContributor.CustomerVuaId, 0m, Line(p, 1m, 1_000m, 5m));

        var ex1 = await Should.ThrowAsync<BusinessException>(() => _orders.UpdateAsync(order.Id, update));
        ex1.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderHasEInvoice);

        var ex2 = await Should.ThrowAsync<BusinessException>(() => _orders.DeleteAsync(order.Id));
        ex2.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderHasEInvoice);
    }

    [Fact]
    public async Task Snapshot_Should_Not_Change_When_Customer_Is_Edited()
    {
        var customerId = await SeedCustomerAsync("KH-EI-7", "0312345678");
        var order = await CreateConfirmedOrderAsync("EI-7", customerId);

        var invoice = await IssueAsync(order.Id);
        invoice.BuyerTaxCode.ShouldBe("0312345678");
        invoice.BuyerLegalName.ShouldBe("Công ty KH-EI-7");
        invoice.BuyerName.ShouldBe("Khách KH-EI-7");

        await WithUnitOfWorkAsync(async () =>
        {
            var c = await _customers.GetAsync(customerId);
            c.FullName = "Tên mới";
            c.LegalName = "Pháp danh mới";
            c.SetTaxCode("0109999999");
            await _customers.UpdateAsync(c, autoSave: true);
        });

        var reloaded = await LoadAsync(invoice.Id);
        reloaded.BuyerTaxCode.ShouldBe("0312345678");
        reloaded.BuyerLegalName.ShouldBe("Công ty KH-EI-7");
        reloaded.BuyerName.ShouldBe("Khách KH-EI-7");
    }

    [Fact]
    public async Task Cancel_Should_Work_Only_When_Issued_And_Allow_Reissue()
    {
        var order = await CreateConfirmedOrderAsync("EI-8");
        _fake.FailNext(1);
        var failed = await IssueAsync(order.Id);

        var notIssued = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () => { await _manager.CancelAsync(failed.Id, "Sai thông tin"); }));
        notIssued.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceNotIssued);

        EInvoice? issued = null;
        await WithUnitOfWorkAsync(async () => { issued = await _manager.RetryAsync(failed.Id); });
        issued!.Status.ShouldBe(EInvoiceStatus.Issued);

        var noReason = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () => { await _manager.CancelAsync(issued.Id, "  "); }));
        noReason.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceCancelReasonRequired);

        EInvoice? cancelled = null;
        await WithUnitOfWorkAsync(async () => { cancelled = await _manager.CancelAsync(issued.Id, "Sai thông tin"); });
        cancelled!.Status.ShouldBe(EInvoiceStatus.Cancelled);
        cancelled.CancelledAt.ShouldNotBeNull();
        _fake.CancelRequests.ShouldHaveSingleItem().ProviderInvoiceId.ShouldBe(issued.ProviderInvoiceId);

        var again = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () => { await _manager.CancelAsync(issued.Id, "Lần hai"); }));
        again.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceNotIssued);

        // Hoá đơn đã huỷ không chiếm chỗ: xuất lại ra hoá đơn mới.
        var reissued = await IssueAsync(order.Id);
        reissued.Id.ShouldNotBe(issued.Id);
        reissued.Status.ShouldBe(EInvoiceStatus.Issued);
        issued.IdempotencyKey.ShouldBe($"{order.Id:N}-0");
        reissued.IdempotencyKey.ShouldBe($"{order.Id:N}-1");
    }

    [Fact]
    public async Task Lost_Invoice_Row_Should_Reuse_Same_Key_And_Not_Issue_Twice()
    {
        // Mô phỏng: provider đã phát hành nhưng UoW rollback nên dòng EInvoice biến mất
        // (test module tắt transaction nên phải xoá cứng dòng để tái hiện).
        var order = await CreateConfirmedOrderAsync("EI-11");
        var first = await IssueAsync(order.Id);
        var firstKey = first.IdempotencyKey;
        var firstNo = first.InvoiceNo;

        await WithUnitOfWorkAsync(async () =>
        {
            var row = await _invoices.GetAsync(first.Id);
            await _invoices.HardDeleteAsync(row, autoSave: true);
        });

        var again = await IssueAsync(order.Id);

        again.Id.ShouldNotBe(first.Id);
        again.IdempotencyKey.ShouldBe(firstKey);
        again.InvoiceNo.ShouldBe(firstNo);
        _fake.IssueRequests.Select(x => x.IdempotencyKey).ShouldBe(new[] { firstKey, firstKey });
        _fake.IssuedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Exception_After_Issue_In_Same_Uow_Should_Reuse_Key_On_Next_Call()
    {
        var order = await CreateConfirmedOrderAsync("EI-12");

        await Should.ThrowAsync<InvalidOperationException>(() => WithUnitOfWorkAsync(async () =>
        {
            await _manager.RequestIssueAsync(order.Id);
            throw new InvalidOperationException("save failed");
        }));

        // Dù dòng còn hay mất, lần gọi sau không được tạo hoá đơn thứ hai ở provider.
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var row in await _invoices.GetListAsync(x => x.SalesOrderId == order.Id))
                await _invoices.HardDeleteAsync(row, autoSave: true);
        });
        await IssueAsync(order.Id);

        _fake.IssueRequests.Select(x => x.IdempotencyKey).Distinct().ShouldHaveSingleItem().ShouldBe($"{order.Id:N}-0");
        _fake.IssuedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Cancel_Order_With_Issued_EInvoice_Should_Throw_Until_Invoice_Cancelled()
    {
        var order = await CreateConfirmedOrderAsync("EI-13");
        var invoice = await IssueAsync(order.Id);

        var ex = await Should.ThrowAsync<BusinessException>(() => _orders.CancelAsync(order.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SalesOrderHasEInvoice);

        await WithUnitOfWorkAsync(async () => { await _manager.CancelAsync(invoice.Id, "Huỷ đơn"); });

        var cancelled = await _orders.CancelAsync(order.Id);
        cancelled.Status.ShouldBe(SalesOrderStatus.Cancelled);
    }

    [Fact]
    public async Task Retry_When_Order_Totals_Changed_Should_Not_Call_Provider()
    {
        var order = await CreateConfirmedOrderAsync("EI-14");
        _fake.FailNext(1);
        var failed = await IssueAsync(order.Id);
        failed.AttemptCount.ShouldBe(1);

        await WithUnitOfWorkAsync(async () =>
        {
            var repo = GetRequiredService<IRepository<Arily.Sales.SalesOrder, Guid>>();
            var o = await repo.GetAsync(order.Id);
            o.SetAmounts(o.TotalAmount + 1_000m, o.DiscountAmount);
            await repo.UpdateAsync(o, autoSave: true);
        });

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () => { await _manager.RetryAsync(failed.Id); }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceTotalMismatch);

        _fake.IssueRequests.Count.ShouldBe(1);
        var reloaded = await LoadAsync(failed.Id);
        reloaded.Status.ShouldBe(EInvoiceStatus.Failed);
        reloaded.LastError.ShouldBe("ORDER_CHANGED");
        reloaded.AttemptCount.ShouldBe(2);
    }

    [Fact]
    public async Task Cancel_Provider_Error_Should_Keep_Invoice_Issued()
    {
        var order = await CreateConfirmedOrderAsync("EI-9");
        var invoice = await IssueAsync(order.Id);
        _fake.FailCancel(true);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            WithUnitOfWorkAsync(async () => { await _manager.CancelAsync(invoice.Id, "Huỷ"); }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceProviderError);

        (await LoadAsync(invoice.Id)).Status.ShouldBe(EInvoiceStatus.Issued);
    }

    [Fact]
    public async Task Other_Tenant_Should_Not_See_Invoice()
    {
        var order = await CreateConfirmedOrderAsync("EI-10");
        var invoice = await IssueAsync(order.Id);

        using (_currentTenant.Change(Guid.NewGuid()))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                (await _invoices.CountAsync(x => x.Id == invoice.Id)).ShouldBe(0);
                (await _invoices.FindAsync(invoice.Id)).ShouldBeNull();
            });
        }
    }
}
