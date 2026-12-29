using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Finance.FarmerPayments;
using Shouldly;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>Bộ test nền giai đoạn 0: cô lập tenant, làm tròn tiền, vòng đời phiếu cân.</summary>
public class FoundationTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IFarmerPaymentAppService _paymentAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly FarmerDebtLedgerManager _manager;
    private readonly ICurrentTenant _currentTenant;

    public FoundationTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _paymentAppService = GetRequiredService<IFarmerPaymentAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _manager = GetRequiredService<FarmerDebtLedgerManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    // ---------- 1. Cô lập tenant ----------

    [Fact]
    public async Task Tenant_B_Should_Not_See_Data_Of_Tenant_A()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        Guid farmerA, orderA;
        using (_currentTenant.Change(tenantA))
        {
            (farmerA, orderA) = await CreateFarmerOrderTicketAsync("ISO-A", 12_500, 100, 2, "req-iso");
            await _paymentAppService.CreateAsync(NewPayment(farmerA, 100_000, "pay-iso"));

            (await GetLedgerRowsAsync(farmerA)).Count.ShouldBe(2);
            (await _ticketAppService.GetListAsync(orderA)).Items.Count.ShouldBe(1);
            (await _paymentAppService.GetListAsync(new GetFarmerPaymentListInput { FarmerId = farmerA })).TotalCount.ShouldBe(1);
        }

        using (_currentTenant.Change(tenantB))
        {
            (await GetLedgerRowsAsync(farmerA)).Count.ShouldBe(0);
            (await _ticketAppService.GetListAsync(orderA)).Items.Count.ShouldBe(0);
            var payments = await _paymentAppService.GetListAsync(new GetFarmerPaymentListInput { FarmerId = farmerA });
            payments.TotalCount.ShouldBe(0);
            payments.Items.Count.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Same_ClientRequestId_In_Two_Tenants_Should_Not_Be_Treated_As_Duplicate()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        Guid ticketA, ticketB, paymentA, paymentB;

        using (_currentTenant.Change(tenantA))
        {
            var (farmer, order) = await CreateFarmerOrderTicketAsync("DUP-A", 12_500, 100, 2, "req-shared");
            ticketA = (await _ticketAppService.GetListAsync(order)).Items.Single().Id;
            paymentA = (await _paymentAppService.CreateAsync(NewPayment(farmer, 100_000, "pay-shared"))).Id;
        }

        using (_currentTenant.Change(tenantB))
        {
            var (farmer, order) = await CreateFarmerOrderTicketAsync("DUP-B", 12_500, 100, 2, "req-shared");
            ticketB = (await _ticketAppService.GetListAsync(order)).Items.Single().Id;
            paymentB = (await _paymentAppService.CreateAsync(NewPayment(farmer, 100_000, "pay-shared"))).Id;

            (await GetLedgerRowsAsync(farmer)).Count.ShouldBe(2);
        }

        ticketB.ShouldNotBe(ticketA);
        paymentB.ShouldNotBe(paymentA);
    }

    // ---------- 2. Tiền ----------

    [Fact]
    public async Task Ledger_Amount_Should_Be_Rounded_To_Whole_Dong()
    {
        // Net 12,345 kg x 7.777 = 96.007,065 -> 96.007
        var (farmerId, _) = await CreateFarmerOrderTicketAsync("RND-1", 7_777, 12.345m, 0m, null);

        var rows = await GetLedgerRowsAsync(farmerId);
        rows.Count.ShouldBe(1);
        rows[0].Amount.ShouldBe(96_007m);
        rows[0].Amount.ShouldBe(decimal.Truncate(rows[0].Amount));
        rows[0].RunningBalance.ShouldBe(96_007m);
    }

    [Fact]
    public async Task Ledger_Amount_At_Midpoint_Should_Round_Away_From_Zero()
    {
        // 0,5 kg x 12.345 = 6.172,5 -> 6.173 (AwayFromZero; làm tròn banker sẽ ra 6.172)
        var (farmerId, _) = await CreateFarmerOrderTicketAsync("RND-2", 12_345, 0.5m, 0m, null);

        (await GetLedgerRowsAsync(farmerId)).Single().Amount.ShouldBe(6_173m);
    }

    [Fact]
    public async Task PurchaseOrder_GrossAmount_Should_Be_Rounded()
    {
        var farmerId = await CreateFarmerAsync("RND-3");
        var order = await CreateOrderAsync(farmerId, "PO-RND-3", 7_777, expectedKg: 12.345m);

        order.GrossAmount.ShouldBe(96_007m);
    }

    // ---------- 3. Vòng đời ----------

    [Fact]
    public async Task Create_Delete_Ticket_Should_Leave_Purchase_And_One_Reversal_And_Zero_Balance()
    {
        var (farmerId, orderId) = await CreateFarmerOrderTicketAsync("LIFE", 12_500, 100, 2, null);
        var ticketId = (await _ticketAppService.GetListAsync(orderId)).Items.Single().Id;

        await _ticketAppService.DeleteAsync(ticketId);

        var rows = await GetLedgerRowsAsync(farmerId);
        rows.Count.ShouldBe(2);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Purchase).ShouldBe(1);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Reversal).ShouldBe(1);
        rows.Last().RunningBalance.ShouldBe(0m);

        // Xoá lần 2: phiếu đã xoá mềm nên không tìm thấy, không ghi thêm Reversal.
        await Should.ThrowAsync<EntityNotFoundException>(() => _ticketAppService.DeleteAsync(ticketId));
        (await GetLedgerRowsAsync(farmerId)).Count.ShouldBe(2);

        // Đảo trực tiếp qua manager lần nữa cũng idempotent.
        await WithUnitOfWorkAsync(() =>
            _manager.ReverseAsync(farmerId, FarmerDebtLedgerType.Purchase, $"WT-{ticketId:N}", "Xoá lần 2"));
        (await GetLedgerRowsAsync(farmerId)).Count(x => x.LedgerType == FarmerDebtLedgerType.Reversal).ShouldBe(1);
    }

    // ---------- helpers ----------

    private static CreateFarmerPaymentDto NewPayment(Guid farmerId, decimal amount, string? clientRequestId) => new()
    {
        FarmerId = farmerId,
        Amount = amount,
        PaymentMethod = PaymentMethod.BankTransfer,
        PaidAt = DateTime.UtcNow,
        BankReference = "FT123",
        ClientRequestId = clientRequestId
    };

    private async Task<Guid> CreateFarmerAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-" + suffix, "Nong dan " + suffix, "09" + Random.Shared.Next(10_000_000, 99_999_999));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    private async Task<PurchaseOrderDto> CreateOrderAsync(Guid farmerId, string orderNo, decimal unitPrice, decimal expectedKg = 100)
    {
        var session = new CollectionSession(Guid.NewGuid(), _currentTenant.Id, "S-" + orderNo, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        return await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmerId,
            ProductId = Guid.NewGuid(),
            OrderNo = orderNo,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = expectedKg,
            UnitPrice = unitPrice
        });
    }

    private async Task<(Guid FarmerId, Guid OrderId)> CreateFarmerOrderTicketAsync(
        string suffix, decimal unitPrice, decimal gross, decimal tare, string? clientRequestId)
    {
        var farmerId = await CreateFarmerAsync(suffix);
        var order = await CreateOrderAsync(farmerId, "PO-" + suffix, unitPrice);

        await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-" + suffix,
            GrossWeightKg = gross,
            TareWeightKg = tare,
            WeighedAt = DateTime.UtcNow,
            ClientRequestId = clientRequestId
        });

        return (farmerId, order.Id);
    }

    private Task<List<FarmerDebtLedger>> GetLedgerRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
        {
            var query = (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime);
            return await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(query);
        });
}
