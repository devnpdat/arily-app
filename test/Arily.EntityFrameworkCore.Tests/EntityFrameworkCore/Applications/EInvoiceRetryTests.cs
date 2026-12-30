using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.EInvoicing;
using Arily.Enums;
using Arily.Sales.SalesOrders;
using Arily.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class EInvoiceRetryTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ISalesOrderAppService _orders;
    private readonly EInvoiceManager _manager;
    private readonly EInvoiceSellerProvider _sellers;
    private readonly IEInvoiceAppService _appService;
    private readonly FakeEInvoiceProvider _fake;
    private readonly ISettingManager _settings;
    private readonly IRepository<Product, Guid> _products;
    private readonly IRepository<EInvoice, Guid> _invoices;
    private readonly ICurrentTenant _currentTenant;

    public EInvoiceRetryTests()
    {
        _orders = GetRequiredService<ISalesOrderAppService>();
        _manager = GetRequiredService<EInvoiceManager>();
        _sellers = GetRequiredService<EInvoiceSellerProvider>();
        _appService = GetRequiredService<IEInvoiceAppService>();
        _fake = GetRequiredService<FakeEInvoiceProvider>();
        _settings = GetRequiredService<ISettingManager>();
        _products = GetRequiredService<IRepository<Product, Guid>>();
        _invoices = GetRequiredService<IRepository<EInvoice, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _fake.Reset();
    }

    private Task SeedHostSellerAsync() => Task.WhenAll(
        _settings.SetGlobalAsync(ArilySettings.EInvoiceSellerName, "Cong ty ban hang"),
        _settings.SetGlobalAsync(ArilySettings.EInvoiceSellerTaxCode, "0301234567"));

    private async Task<Guid> CreateConfirmedOrderAsync(string orderNo)
    {
        var productId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _products.InsertAsync(
                new Product(productId, null, Guid.NewGuid(), Guid.NewGuid(), "P-" + orderNo, "Sau rieng " + orderNo),
                autoSave: true);
        });

        var order = await _orders.CreateAsync(new CreateUpdateSalesOrderDto
        {
            OrderNo = orderNo,
            CustomerId = ArilyCrmTestDataSeedContributor.CustomerVuaId,
            OrderDate = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc),
            Details = new List<CreateUpdateSalesOrderDetailDto>
            {
                new() { ProductId = productId, QuantityKg = 10m, UnitPrice = 20_000m, VatRate = 5m }
            }
        });
        return (await _orders.ConfirmAsync(order.Id)).Id;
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

    private static DateTime Later => DateTime.UtcNow.AddDays(2);

    [Fact]
    public async Task Worker_Should_Issue_After_Provider_Failure_Once_Due()
    {
        await SeedHostSellerAsync();
        var orderId = await CreateConfirmedOrderAsync("RT-1");
        _fake.FailNext(1);
        var failed = await IssueAsync(orderId);

        failed.Status.ShouldBe(EInvoiceStatus.Failed);
        failed.NextRetryAt.ShouldNotBeNull();
        failed.NextRetryAt!.Value.ShouldBeGreaterThan(DateTime.UtcNow);

        // Chưa đến hạn: không gọi provider.
        (await _manager.RetryDueAsync(DateTime.UtcNow, 5)).Processed.ShouldBe(0);
        _fake.IssueRequests.Count.ShouldBe(1);

        var result = await _manager.RetryDueAsync(Later, 5);

        result.Processed.ShouldBe(1);
        result.Issued.ShouldBe(1);
        var reloaded = await LoadAsync(failed.Id);
        reloaded.Status.ShouldBe(EInvoiceStatus.Issued);
        reloaded.NextRetryAt.ShouldBeNull();
        reloaded.LastError.ShouldBeNull();
    }

    [Fact]
    public async Task Worker_Should_Stop_After_Max_Retries_And_Keep_Failed()
    {
        await SeedHostSellerAsync();
        var orderId = await CreateConfirmedOrderAsync("RT-2");
        _fake.FailNext(100);
        var invoice = await IssueAsync(orderId);

        for (var i = 0; i < 6; i++)
            await _manager.RetryDueAsync(Later, 3);

        var reloaded = await LoadAsync(invoice.Id);
        reloaded.Status.ShouldBe(EInvoiceStatus.Failed);
        reloaded.AttemptCount.ShouldBe(3);
        _fake.IssueRequests.Count.ShouldBe(3);
        (await _manager.RetryDueAsync(Later, 3)).Processed.ShouldBe(0);
    }

    [Fact]
    public async Task Worker_Run_Twice_Should_Not_Issue_Twice()
    {
        await SeedHostSellerAsync();
        var orderId = await CreateConfirmedOrderAsync("RT-3");
        _fake.FailNext(1);
        var failed = await IssueAsync(orderId);

        var first = await _manager.RetryDueAsync(Later, 5);
        var second = await _manager.RetryDueAsync(Later, 5);

        first.Issued.ShouldBe(1);
        second.Processed.ShouldBe(0);
        _fake.IssuedCount.ShouldBe(1);
        _fake.IssueRequests.Count.ShouldBe(2);
        (await LoadAsync(failed.Id)).Status.ShouldBe(EInvoiceStatus.Issued);
    }

    [Fact]
    public async Task One_Failing_Invoice_Should_Not_Block_Others()
    {
        await SeedHostSellerAsync();
        var orderA = await CreateConfirmedOrderAsync("RT-4A");
        var orderB = await CreateConfirmedOrderAsync("RT-4B");
        _fake.FailNext(2);
        var invoiceA = await IssueAsync(orderA);
        var invoiceB = await IssueAsync(orderB);

        // Đơn B đổi tổng tiền: thử lại hoá đơn B ném lỗi, hoá đơn A vẫn phải được phát hành.
        await WithUnitOfWorkAsync(async () =>
        {
            var repo = GetRequiredService<IRepository<Arily.Sales.SalesOrder, Guid>>();
            var o = await repo.GetAsync(orderB);
            o.SetAmounts(o.TotalAmount + 1_000m, o.DiscountAmount);
            await repo.UpdateAsync(o, autoSave: true);
        });

        var result = await _manager.RetryDueAsync(Later, 5);

        result.Processed.ShouldBe(2);
        result.Issued.ShouldBe(1);
        result.Failed.ShouldBe(1);
        (await LoadAsync(invoiceA.Id)).Status.ShouldBe(EInvoiceStatus.Issued);
        var b = await LoadAsync(invoiceB.Id);
        b.Status.ShouldBe(EInvoiceStatus.Failed);
        b.LastError.ShouldBe("ORDER_CHANGED");

        // Đơn đổi tổng tiền không được thử lại tự động nữa.
        (await _manager.RetryDueAsync(Later, 5)).Processed.ShouldBe(0);
    }

    [Fact]
    public async Task Issue_Without_Seller_Name_Or_TaxCode_Should_Throw_And_Create_Nothing()
    {
        var orderId = await CreateConfirmedOrderAsync("RT-5");

        var ex = await Should.ThrowAsync<BusinessException>(() => IssueAsync(orderId));

        ex.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceSellerInfoMissing);
        _fake.IssueRequests.ShouldBeEmpty();
        await WithUnitOfWorkAsync(async () =>
        {
            (await _invoices.CountAsync(x => x.SalesOrderId == orderId)).ShouldBe(0);
        });

        // Có tên mà thiếu MST vẫn lỗi.
        await _settings.SetGlobalAsync(ArilySettings.EInvoiceSellerName, "Cong ty ban hang");
        var ex2 = await Should.ThrowAsync<BusinessException>(() => IssueAsync(orderId));
        ex2.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceSellerInfoMissing);
    }

    [Fact]
    public async Task Tenant_Seller_Setting_Should_Override_Global_And_Be_Sent_To_Provider()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        await SeedHostSellerAsync();
        await _settings.SetForTenantAsync(tenantId, ArilySettings.EInvoiceSellerName, "Cong ty tenant");
        await _settings.SetForTenantAsync(tenantId, ArilySettings.EInvoiceSellerTaxCode, "0109876543-001");

        using (_currentTenant.Change(tenantId))
        {
            var seller = await _sellers.GetRequiredAsync();
            seller.Name.ShouldBe("Cong ty tenant");
            seller.TaxCode.ShouldBe("0109876543-001");
        }

        // Tenant chưa đặt thì dùng giá trị chung.
        using (_currentTenant.Change(otherTenantId))
        {
            var seller = await _sellers.GetRequiredAsync();
            seller.Name.ShouldBe("Cong ty ban hang");
            seller.TaxCode.ShouldBe("0301234567");
        }

        var orderId = await CreateConfirmedOrderAsync("RT-6");
        await IssueAsync(orderId);
        var request = _fake.IssueRequests.ShouldHaveSingleItem();
        request.Seller.Name.ShouldBe("Cong ty ban hang");
        request.Seller.TaxCode.ShouldBe("0301234567");
    }

    [Fact]
    public async Task AppService_Should_Validate_And_Normalize_Seller_TaxCode()
    {
        var tenantId = Guid.NewGuid();
        using (_currentTenant.Change(tenantId))
        {
            var bad = await Should.ThrowAsync<BusinessException>(() =>
                _appService.UpdateSellerSettingsAsync(new EInvoiceSellerSettingsDto { Name = "A", TaxCode = "12345" }));
            bad.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceSellerTaxCodeInvalid);

            var saved = await _appService.UpdateSellerSettingsAsync(new EInvoiceSellerSettingsDto
            {
                Name = "  Cong ty A  ",
                TaxCode = " 0312345678001 ",
                Address = "Dia chi",
                Phone = "0900000000",
                Email = "a@example.com",
                BankAccount = "123456"
            });

            saved.Name.ShouldBe("Cong ty A");
            saved.TaxCode.ShouldBe("0312345678-001");
            (await _appService.GetSellerSettingsAsync()).Address.ShouldBe("Dia chi");
        }
    }

    [Theory]
    [InlineData("0312345678", "0312345678")]
    [InlineData(" 0312345678 ", "0312345678")]
    [InlineData("0312345678-001", "0312345678-001")]
    [InlineData("0312345678001", "0312345678-001")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeTaxCode_Should_Accept_Valid_Formats(string? input, string? expected)
        => EInvoiceSellerProvider.NormalizeTaxCode(input).ShouldBe(expected);

    [Theory]
    [InlineData("123")]
    [InlineData("03123456789")]
    [InlineData("0312345678-01")]
    [InlineData("03123abc78")]
    public void NormalizeTaxCode_Should_Reject_Invalid_Formats(string input)
    {
        var ex = Should.Throw<BusinessException>(() => EInvoiceSellerProvider.NormalizeTaxCode(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.EInvoiceSellerTaxCodeInvalid);
    }
}
