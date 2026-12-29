using System;
using System.Collections.Generic;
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
using Volo.Abp.Validation;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerPaymentTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IFarmerPaymentAppService _paymentAppService;
    private readonly IPurchaseAdvanceAppService _advanceAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;

    public FarmerPaymentTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _paymentAppService = GetRequiredService<IFarmerPaymentAppService>();
        _advanceAppService = GetRequiredService<IPurchaseAdvanceAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
    }

    [Fact]
    public async Task Payment_Should_Reduce_Balance()
    {
        var (farmerId, _) = await CreateFarmerWithTicketAsync("A");

        await _paymentAppService.CreateAsync(NewPayment(farmerId, 1_000_000));

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(2);
        rows.Last().LedgerType.ShouldBe(FarmerDebtLedgerType.Payment);
        rows.Last().Amount.ShouldBe(-1_000_000);
        rows.Last().RunningBalance.ShouldBe(225_000);
    }

    [Fact]
    public async Task Delete_Payment_Should_Post_Reversal_And_Restore_Balance()
    {
        var (farmerId, _) = await CreateFarmerWithTicketAsync("B");
        var payment = await _paymentAppService.CreateAsync(NewPayment(farmerId, 1_000_000));

        await _paymentAppService.DeleteAsync(payment.Id);

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(3);
        var reversal = rows.Single(x => x.LedgerType == FarmerDebtLedgerType.Reversal);
        reversal.ReferenceNo.ShouldBe($"REV-PAY-{payment.Id:N}");
        reversal.Amount.ShouldBe(1_000_000);
        reversal.RunningBalance.ShouldBe(1_225_000);
    }

    [Fact]
    public async Task Payment_With_Non_Positive_Amount_Should_Throw_BusinessException()
    {
        var (farmerId, _) = await CreateFarmerWithTicketAsync("C");

        // Guard ở entity: 0 và số âm
        foreach (var bad in new[] { 0m, -5m })
        {
            var ex = Should.Throw<BusinessException>(() => new FarmerPayment(
                Guid.NewGuid(), null, farmerId, null, bad, PaymentMethod.Cash, DateTime.UtcNow));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerPaymentAmountMustBePositive);
        }

        // Qua AppService: 0.4 qua được [Range] của DTO nhưng làm tròn về 0 -> BusinessException
        var ex2 = await Should.ThrowAsync<BusinessException>(
            () => _paymentAppService.CreateAsync(NewPayment(farmerId, 0.4m)));
        ex2.Code.ShouldBe(ArilyDomainErrorCodes.FarmerPaymentAmountMustBePositive);

        // 0 / âm bị chặn sớm hơn bởi validation DTO
        await Should.ThrowAsync<AbpValidationException>(
            () => _paymentAppService.CreateAsync(NewPayment(farmerId, 0)));

        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Payment_For_Unknown_Farmer_Should_Throw()
    {
        await Should.ThrowAsync<UserFriendlyException>(
            () => _paymentAppService.CreateAsync(NewPayment(Guid.NewGuid(), 1_000)));
    }

    [Fact]
    public async Task Payment_With_Order_Of_Another_Farmer_Should_Throw_BusinessException()
    {
        var (farmerA, _) = await CreateFarmerWithTicketAsync("E");
        var (_, orderOfB) = await CreateFarmerWithTicketAsync("F");

        var input = NewPayment(farmerA, 100_000);
        input.PurchaseOrderId = orderOfB;

        var ex = await Should.ThrowAsync<BusinessException>(() => _paymentAppService.CreateAsync(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerPaymentOrderFarmerMismatch);

        (await GetRowsAsync(farmerA)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Payment_With_Unknown_Order_Should_Throw_BusinessException()
    {
        var (farmerId, _) = await CreateFarmerWithTicketAsync("G");

        var input = NewPayment(farmerId, 100_000);
        input.PurchaseOrderId = Guid.NewGuid();

        var ex = await Should.ThrowAsync<BusinessException>(() => _paymentAppService.CreateAsync(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerPaymentOrderNotFound);
    }

    [Fact]
    public async Task Payment_With_Own_Order_Should_Succeed()
    {
        var (farmerId, orderId) = await CreateFarmerWithTicketAsync("H");

        var input = NewPayment(farmerId, 100_000);
        input.PurchaseOrderId = orderId;

        var result = await _paymentAppService.CreateAsync(input);
        result.PurchaseOrderId.ShouldBe(orderId);
    }

    [Fact]
    public async Task Payment_With_Invalid_PaymentMethod_Should_Throw_ValidationException()
    {
        var (farmerId, orderId) = await CreateFarmerWithTicketAsync("I");

        var payment = NewPayment(farmerId, 100_000);
        payment.PaymentMethod = (PaymentMethod)7;
        await Should.ThrowAsync<AbpValidationException>(() => _paymentAppService.CreateAsync(payment));

        await Should.ThrowAsync<AbpValidationException>(() => _advanceAppService.CreateAsync(new CreatePurchaseAdvanceDto
        {
            PurchaseOrderId = orderId,
            FarmerId = farmerId,
            Amount = 100_000,
            PaymentMethod = (PaymentMethod)7,
            AdvancedAt = DateTime.UtcNow
        }));

        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Advance_With_Cash_Should_Still_Post_Ledger()
    {
        var (farmerId, orderId) = await CreateFarmerWithTicketAsync("D");

        var advance = await _advanceAppService.CreateAsync(new CreatePurchaseAdvanceDto
        {
            PurchaseOrderId = orderId,
            FarmerId = farmerId,
            Amount = 500_000,
            PaymentMethod = PaymentMethod.Cash,
            AdvancedAt = DateTime.UtcNow
        });

        advance.PaymentMethod.ShouldBe(PaymentMethod.Cash);

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(2);
        rows.Last().LedgerType.ShouldBe(FarmerDebtLedgerType.Advance);
        rows.Last().Amount.ShouldBe(-500_000);
        rows.Last().RunningBalance.ShouldBe(725_000);
        rows.Last().ReferenceNo.ShouldBe($"ADV-{advance.Id:N}");
        rows.Last().Note.ShouldBe("Tạm ứng (Cash)");
    }

    private static CreateFarmerPaymentDto NewPayment(Guid farmerId, decimal amount) => new()
    {
        FarmerId = farmerId,
        Amount = amount,
        PaymentMethod = PaymentMethod.BankTransfer,
        PaidAt = DateTime.UtcNow,
        BankReference = "FT123"
    };

    /// <summary>Tạo nông dân + đơn + phiếu cân 1.225.000 (100kg - 2kg bì x 12.500).</summary>
    private async Task<(Guid FarmerId, Guid OrderId)> CreateFarmerWithTicketAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "F-PAY-" + suffix, "Nong dan " + suffix, "09000000" + suffix.Length);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), null, "S-PAY-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-PAY-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

        await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-PAY-" + suffix,
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        });

        return (farmer.Id, order.Id);
    }

    private Task<List<FarmerDebtLedger>> GetRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
        {
            var query = (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime);
            return await GetRequiredService<Volo.Abp.Linq.IAsyncQueryableExecuter>().ToListAsync(query);
        });
}
