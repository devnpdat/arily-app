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
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class ClientRequestIdTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IFarmerPaymentAppService _paymentAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<FarmerPayment, Guid> _paymentRepository;
    private readonly FarmerDebtLedgerManager _manager;

    public ClientRequestIdTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _paymentAppService = GetRequiredService<IFarmerPaymentAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _ticketRepository = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        _paymentRepository = GetRequiredService<IRepository<FarmerPayment, Guid>>();
        _manager = GetRequiredService<FarmerDebtLedgerManager>();
    }

    [Fact]
    public async Task Ticket_Same_ClientRequestId_Twice_Should_Create_One_Ticket_And_One_Purchase_Row()
    {
        var (farmerId, orderId) = await CreateFarmerAndOrderAsync("T1");
        var input = NewTicket(orderId, "WT-CRI-1", "req-ticket-1");

        var first = await _ticketAppService.CreateAsync(input);
        var second = await _ticketAppService.CreateAsync(input);

        second.Id.ShouldBe(first.Id);
        second.ClientRequestId.ShouldBe("req-ticket-1");
        (await CountTicketsAsync(orderId)).ShouldBe(1);

        var rows = await GetRowsAsync(farmerId);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Purchase).ShouldBe(1);
        rows.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Payment_Same_ClientRequestId_Twice_Should_Create_One_Payment_And_One_Ledger_Row()
    {
        var (farmerId, _) = await CreateFarmerAndOrderAsync("P1");
        var input = NewPayment(farmerId, "req-pay-1");

        var first = await _paymentAppService.CreateAsync(input);
        var second = await _paymentAppService.CreateAsync(input);

        second.Id.ShouldBe(first.Id);
        var payments = await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                (await _paymentRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)));
        payments.Count.ShouldBe(1);

        var rows = await GetRowsAsync(farmerId);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Payment).ShouldBe(1);
    }

    [Fact]
    public async Task Null_ClientRequestId_Twice_Should_Create_Two_Records_As_Before()
    {
        var (farmerId, orderId) = await CreateFarmerAndOrderAsync("N1");

        var t1 = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-CRI-N1", null));
        var t2 = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-CRI-N2", null));
        var p1 = await _paymentAppService.CreateAsync(NewPayment(farmerId, null));
        var p2 = await _paymentAppService.CreateAsync(NewPayment(farmerId, null));

        t2.Id.ShouldNotBe(t1.Id);
        p2.Id.ShouldNotBe(p1.Id);
        (await CountTicketsAsync(orderId)).ShouldBe(2);
        (await GetRowsAsync(farmerId)).Count.ShouldBe(4);
    }

    // Lưu ý: test này chạy trên SQLite in-memory dùng 1 connection chung, nên KHÔNG chứng minh được race trên PostgreSQL.
    // Việc khoá giữ tới sau commit được kiểm ở FarmerDebtLockTests.
    [Fact]
    public async Task Concurrent_Posts_For_Same_Farmer_Should_Not_Duplicate_RunningBalance()
    {
        var farmerId = Guid.NewGuid();
        var date = new DateTime(2026, 1, 1);

        // Mỗi task một UoW riêng, chạy song song thật (lock cục bộ của ABP tuần tự hoá theo nông dân).
        await Task.WhenAll(Enumerable.Range(1, 5).Select(i =>
            WithUnitOfWorkAsync(() => _manager.PostAsync(
                farmerId, FarmerDebtLedgerType.Purchase, 100_000, null, $"WT-CONC-{i}", date))));

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(5);
        rows.Select(x => x.RunningBalance).Distinct().Count().ShouldBe(5);
        rows.Max(x => x.RunningBalance).ShouldBe(500_000);
        rows.Sum(x => x.Amount).ShouldBe(500_000);
    }

    private static CreateWeighingTicketDto NewTicket(Guid orderId, string ticketNo, string? requestId) => new()
    {
        PurchaseOrderId = orderId,
        TicketNo = ticketNo,
        GrossWeightKg = 100,
        TareWeightKg = 2,
        WeighedAt = DateTime.UtcNow,
        ClientRequestId = requestId
    };

    private static CreateFarmerPaymentDto NewPayment(Guid farmerId, string? requestId) => new()
    {
        FarmerId = farmerId,
        Amount = 100_000,
        PaymentMethod = PaymentMethod.Cash,
        PaidAt = DateTime.UtcNow,
        ClientRequestId = requestId
    };

    private async Task<(Guid FarmerId, Guid OrderId)> CreateFarmerAndOrderAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "F-CRI-" + suffix, "Nong dan " + suffix, "09100000" + suffix.Length);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), null, "S-CRI-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-CRI-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

        return (farmer.Id, order.Id);
    }

    private Task<int> CountTicketsAsync(Guid orderId) =>
        WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IAsyncQueryableExecuter>().CountAsync(
                (await _ticketRepository.GetQueryableAsync()).Where(x => x.PurchaseOrderId == orderId)));

    private Task<List<FarmerDebtLedger>> GetRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
        {
            var query = (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime);
            return await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(query);
        });
}
