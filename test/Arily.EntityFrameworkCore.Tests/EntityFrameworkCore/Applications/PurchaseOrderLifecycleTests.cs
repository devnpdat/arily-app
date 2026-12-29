using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseAdvances;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Finance.FarmerPayments;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class PurchaseOrderLifecycleTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IPurchaseAdvanceAppService _advanceAppService;
    private readonly IFarmerPaymentAppService _paymentAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;

    public PurchaseOrderLifecycleTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _advanceAppService = GetRequiredService<IPurchaseAdvanceAppService>();
        _paymentAppService = GetRequiredService<IFarmerPaymentAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
    }

    [Fact]
    public async Task Valid_Transitions_Persist_Status()
    {
        var (_, order) = await CreateOrderAsync("T1");

        (await _orderAppService.ConfirmAsync(order.Id)).Status.ShouldBe(PurchaseOrderStatus.Confirmed);
        (await _orderAppService.CompleteAsync(order.Id)).Status.ShouldBe(PurchaseOrderStatus.Completed);
        (await _orderAppService.GetAsync(order.Id)).Status.ShouldBe(PurchaseOrderStatus.Completed);
    }

    [Fact]
    public async Task Invalid_Transition_Throws()
    {
        var (_, order) = await CreateOrderAsync("T2");

        var ex = await Should.ThrowAsync<BusinessException>(() => _orderAppService.CompleteAsync(order.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderInvalidStatusTransition);
    }

    [Fact]
    public async Task Cancel_Without_Documents_Succeeds_And_Stores_Reason()
    {
        var (_, order) = await CreateOrderAsync("T3");

        var result = await _orderAppService.CancelAsync(order.Id, new CancelPurchaseOrderDto { Reason = "Het hang" });

        result.Status.ShouldBe(PurchaseOrderStatus.Cancelled);
        var repo = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        var saved = await WithUnitOfWorkAsync(() => repo.GetAsync(order.Id));
        saved.CancelReason.ShouldBe("Het hang");
        saved.CancelledTime.ShouldNotBeNull();
    }

    [Fact]
    public async Task Cancel_Is_Blocked_While_Ticket_Exists_And_Allowed_After_Delete()
    {
        var (_, order) = await CreateOrderAsync("T4");
        var ticket = await CreateTicketAsync(order.Id, "WT-T4");

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _orderAppService.CancelAsync(order.Id, new CancelPurchaseOrderDto { Reason = "x" }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderHasDocuments);
        (await _orderAppService.GetAsync(order.Id)).Status.ShouldBe(PurchaseOrderStatus.Draft);

        await _ticketAppService.DeleteAsync(ticket.Id);

        (await _orderAppService.CancelAsync(order.Id, new CancelPurchaseOrderDto { Reason = "x" }))
            .Status.ShouldBe(PurchaseOrderStatus.Cancelled);
    }

    [Fact]
    public async Task Delete_Order_Is_Blocked_While_Documents_Exist()
    {
        var (_, order) = await CreateOrderAsync("T5");
        await CreateTicketAsync(order.Id, "WT-T5");

        var ex = await Should.ThrowAsync<BusinessException>(() => _orderAppService.DeleteAsync(order.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderHasDocuments);
    }

    [Fact]
    public async Task Create_Ticket_Or_Advance_On_Completed_Order_Is_Blocked()
    {
        var (farmerId, order) = await CreateOrderAsync("T6");
        await _orderAppService.ConfirmAsync(order.Id);
        await _orderAppService.CompleteAsync(order.Id);

        var ex = await Should.ThrowAsync<BusinessException>(() => CreateTicketAsync(order.Id, "WT-T6"));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderNotOpenForDocuments);

        var ex2 = await Should.ThrowAsync<BusinessException>(() => _advanceAppService.CreateAsync(new CreatePurchaseAdvanceDto
        {
            PurchaseOrderId = order.Id,
            FarmerId = farmerId,
            Amount = 100_000,
            PaymentMethod = PaymentMethod.Cash,
            AdvancedAt = DateTime.UtcNow
        }));
        ex2.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderNotOpenForDocuments);
    }

    [Fact]
    public async Task Advance_With_Farmer_Different_From_Order_Is_Rejected_And_Nothing_Is_Written()
    {
        var (_, order) = await CreateOrderAsync("T6B");
        var otherFarmerId = Guid.NewGuid();

        var ex = await Should.ThrowAsync<BusinessException>(() => _advanceAppService.CreateAsync(new CreatePurchaseAdvanceDto
        {
            PurchaseOrderId = order.Id,
            FarmerId = otherFarmerId,
            Amount = 100_000,
            PaymentMethod = PaymentMethod.Cash,
            AdvancedAt = DateTime.UtcNow
        }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseAdvanceOrderFarmerMismatch);

        var advanceRepo = GetRequiredService<IRepository<PurchaseAdvance, Guid>>();
        var ledgerRepo = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        var executer = GetRequiredService<IAsyncQueryableExecuter>();
        var counts = await WithUnitOfWorkAsync(async () =>
        {
            var a = await advanceRepo.GetQueryableAsync();
            var l = await ledgerRepo.GetQueryableAsync();
            var advanceCount = await executer.CountAsync(a.Where(x => x.FarmerId == otherFarmerId || x.PurchaseOrderId == order.Id));
            var ledgerCount = await executer.CountAsync(l.Where(x => x.FarmerId == otherFarmerId));
            return new[] { advanceCount, ledgerCount };
        });
        counts[0].ShouldBe(0);
        counts[1].ShouldBe(0);
    }

    [Fact]
    public async Task Create_Ticket_On_Cancelled_Order_Is_Blocked()
    {
        var (_, order) = await CreateOrderAsync("T7");
        await _orderAppService.CancelAsync(order.Id, new CancelPurchaseOrderDto { Reason = "x" });

        var ex = await Should.ThrowAsync<BusinessException>(() => CreateTicketAsync(order.Id, "WT-T7"));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderNotOpenForDocuments);
    }

    [Fact]
    public async Task Payment_On_Cancelled_Order_Is_Blocked()
    {
        var (farmerId, order) = await CreateOrderAsync("T8");
        await _orderAppService.CancelAsync(order.Id, new CancelPurchaseOrderDto { Reason = "x" });

        var ex = await Should.ThrowAsync<BusinessException>(() => _paymentAppService.CreateAsync(NewPayment(farmerId, order.Id)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderNotOpenForDocuments);
    }

    [Fact]
    public async Task Payment_On_Completed_Order_Is_Allowed()
    {
        var (farmerId, order) = await CreateOrderAsync("T9");
        await CreateTicketAsync(order.Id, "WT-T9");
        await _orderAppService.ConfirmAsync(order.Id);
        await _orderAppService.CompleteAsync(order.Id);

        var payment = await _paymentAppService.CreateAsync(NewPayment(farmerId, order.Id));

        payment.PurchaseOrderId.ShouldBe(order.Id);
    }

    [Fact]
    public async Task Delete_Documents_On_Completed_Order_Is_Blocked()
    {
        var (farmerId, order) = await CreateOrderAsync("T10");
        var ticket = await CreateTicketAsync(order.Id, "WT-T10");
        var advance = await _advanceAppService.CreateAsync(new CreatePurchaseAdvanceDto
        {
            PurchaseOrderId = order.Id,
            FarmerId = farmerId,
            Amount = 100_000,
            PaymentMethod = PaymentMethod.Cash,
            AdvancedAt = DateTime.UtcNow
        });
        var payment = await _paymentAppService.CreateAsync(NewPayment(farmerId, order.Id));
        await _orderAppService.ConfirmAsync(order.Id);
        await _orderAppService.CompleteAsync(order.Id);

        (await Should.ThrowAsync<BusinessException>(() => _ticketAppService.DeleteAsync(ticket.Id)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderLocked);
        (await Should.ThrowAsync<BusinessException>(() => _advanceAppService.DeleteAsync(advance.Id)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderLocked);
        (await Should.ThrowAsync<BusinessException>(() => _paymentAppService.DeleteAsync(payment.Id)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PurchaseOrderLocked);
    }

    private static CreateFarmerPaymentDto NewPayment(Guid farmerId, Guid orderId) => new()
    {
        FarmerId = farmerId,
        PurchaseOrderId = orderId,
        Amount = 100_000,
        PaymentMethod = PaymentMethod.Cash,
        PaidAt = DateTime.UtcNow
    };

    private Task<WeighingTicketDto> CreateTicketAsync(Guid orderId, string ticketNo) =>
        _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = orderId,
            TicketNo = ticketNo,
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        });

    private async Task<(Guid FarmerId, PurchaseOrderDto Order)> CreateOrderAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "F-LC-" + suffix, "Nong dan " + suffix, "09" + Math.Abs(Guid.NewGuid().GetHashCode() % 100000000).ToString("D8"));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), null, "S-LC-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-LC-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });
        return (farmer.Id, order);
    }
}
