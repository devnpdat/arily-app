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
using Arily.Finance.FarmerBankAccounts;
using Arily.Finance.FarmerPaymentIntents;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class FarmerPaymentIntentTests : ArilyEntityFrameworkCoreTestBase
{
    private const string AccountNumber = "0011001234567";

    private readonly IFarmerBankAccountAppService _accountService;
    private readonly IFarmerPaymentIntentAppService _intentService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IRepository<FarmerPayment, Guid> _paymentRepository;
    private readonly IRepository<FarmerPaymentIntent, Guid> _intentRepository;
    private readonly ICurrentTenant _currentTenant;

    public FarmerPaymentIntentTests()
    {
        _accountService = GetRequiredService<IFarmerBankAccountAppService>();
        _intentService = GetRequiredService<IFarmerPaymentIntentAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _paymentRepository = GetRequiredService<IRepository<FarmerPayment, Guid>>();
        _intentRepository = GetRequiredService<IRepository<FarmerPaymentIntent, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Account_Dto_Should_Only_Expose_Last4()
    {
        var farmerId = await CreateFarmerAsync("A1");

        var dto = await _accountService.CreateAsync(NewAccount(farmerId));

        dto.AccountNumberLast4.ShouldBe("4567");
        dto.AccountNumberMasked.ShouldBe("****4567");
        dto.AccountNumberMasked.ShouldNotContain(AccountNumber);
        dto.BankName.ShouldNotBeNull();
        dto.IsDefault.ShouldBeTrue(); // tài khoản đầu tiên tự là mặc định
    }

    [Fact]
    public async Task Only_One_Default_Account_Per_Farmer()
    {
        var farmerId = await CreateFarmerAsync("A2");

        var first = await _accountService.CreateAsync(NewAccount(farmerId));
        var second = await _accountService.CreateAsync(NewAccount(farmerId, isDefault: true));
        var third = await _accountService.CreateAsync(NewAccount(farmerId));

        var list = await _accountService.GetListAsync(farmerId);
        list.Count.ShouldBe(3);
        list.Count(x => x.IsDefault).ShouldBe(1);
        list.Single(x => x.IsDefault).Id.ShouldBe(second.Id);

        await _accountService.SetDefaultAsync(third.Id);
        list = await _accountService.GetListAsync(farmerId);
        list.Count(x => x.IsDefault).ShouldBe(1);
        list.Single(x => x.IsDefault).Id.ShouldBe(third.Id);
        list.Single(x => x.Id == first.Id).IsDefault.ShouldBeFalse();
    }

    [Fact]
    public async Task Create_Intent_Should_Build_Qr_And_Be_Idempotent()
    {
        var farmerId = await CreateFarmerWithDebtAsync("B1");
        await _accountService.CreateAsync(NewAccount(farmerId));

        var input = NewIntent(farmerId, 500_000, "req-b1");
        var a = await _intentService.CreateAsync(input);
        var b = await _intentService.CreateAsync(input);

        b.Id.ShouldBe(a.Id);
        a.Status.ShouldBe(PaymentIntentStatus.Pending);
        a.PaymentRef.Length.ShouldBeLessThanOrEqualTo(25);
        a.AccountNumberMasked.ShouldBe("****4567");

        var qr = await _intentService.GetQrAsync(a.Id);
        qr.QrPayload.ShouldContain("6304");
        qr.QrPayload.ShouldContain(a.PaymentRef);
        qr.AccountNumberLast4.ShouldBe("4567");
        qr.AmountInWords.ShouldBe("Năm trăm nghìn đồng");

        // Tạo intent không ghi sổ
        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Dtos_And_Db_Should_Not_Hold_Plain_Qr()
    {
        typeof(FarmerPaymentIntentDto).GetProperty("QrPayload").ShouldBeNull();
        typeof(FarmerPaymentIntent).GetProperty("QrPayload").ShouldBeNull();

        var farmerId = await CreateFarmerWithDebtAsync("B4");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var a = await _intentService.CreateAsync(NewIntent(farmerId, 100_000, "req-b4"));
        var got = await _intentService.GetAsync(a.Id);
        got.AccountNumberMasked.ShouldBe("****4567");
    }

    [Fact]
    public async Task Same_ClientRequestId_With_Different_Request_Should_Conflict()
    {
        var farmerId = await CreateFarmerWithDebtAsync("B5");
        var otherFarmerId = await CreateFarmerWithDebtAsync("B6");
        await _accountService.CreateAsync(NewAccount(farmerId));
        await _accountService.CreateAsync(NewAccount(otherFarmerId));

        var a = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-b5"));

        var sameAgain = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-b5"));
        sameAgain.Id.ShouldBe(a.Id);

        var ex1 = await Should.ThrowAsync<BusinessException>(
            () => _intentService.CreateAsync(NewIntent(otherFarmerId, 500_000, "req-b5")));
        ex1.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentClientRequestConflict);

        var ex2 = await Should.ThrowAsync<BusinessException>(
            () => _intentService.CreateAsync(NewIntent(farmerId, 600_000, "req-b5")));
        ex2.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentClientRequestConflict);
    }

    [Fact]
    public async Task Cancel_Confirmed_Intent_Should_Throw()
    {
        var farmerId = await CreateFarmerWithDebtAsync("D3");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-d3"));
        await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto());

        var ex = await Should.ThrowAsync<BusinessException>(() => _intentService.CancelAsync(intent.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentInvalidStatus);
    }

    [Fact]
    public async Task Confirm_With_Different_Amount_Should_Note_Difference()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C3");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 1_000_000, "req-c3"));
        var confirmed = await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { PaidAmount = 800_000 });

        var payment = await WithUnitOfWorkAsync(() => _paymentRepository.GetAsync(confirmed.FarmerPaymentId!.Value));
        payment.Note.ShouldNotBeNull();
        payment.Note!.ShouldContain("800");
        payment.Note.ShouldContain("1");
        payment.Note.ShouldContain("thực nhận");
    }

    [Fact]
    public async Task Create_Intent_Above_Debt_Should_Throw()
    {
        var farmerId = await CreateFarmerWithDebtAsync("B2"); // nợ 1.225.000
        await _accountService.CreateAsync(NewAccount(farmerId));

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _intentService.CreateAsync(NewIntent(farmerId, 1_225_001, "req-b2")));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentAmountExceedsDebt);
    }

    [Fact]
    public async Task Create_Intent_Without_Bank_Account_Should_Throw()
    {
        var farmerId = await CreateFarmerWithDebtAsync("B3");

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _intentService.CreateAsync(NewIntent(farmerId, 100_000, "req-b3")));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerBankAccountRequired);
    }

    [Fact]
    public async Task Confirm_Should_Post_Ledger_Once_And_Be_Idempotent()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C1");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 1_000_000, "req-c1"));

        var first = await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT999" });
        var second = await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT999" });

        first.Status.ShouldBe(PaymentIntentStatus.Confirmed);
        second.Status.ShouldBe(PaymentIntentStatus.Confirmed);
        second.FarmerPaymentId.ShouldBe(first.FarmerPaymentId);

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(2);
        rows.Last().LedgerType.ShouldBe(FarmerDebtLedgerType.Payment);
        rows.Last().Amount.ShouldBe(-1_000_000);
        rows.Last().RunningBalance.ShouldBe(225_000);
        rows.Last().ReferenceNo.ShouldBe($"PQR-{intent.Id:N}");

        var payments = await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                (await _paymentRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)));
        payments.Count.ShouldBe(1);
        payments[0].PaymentMethod.ShouldBe(PaymentMethod.VietQr);
    }

    [Fact]
    public async Task Delete_Payment_Created_By_VietQr_Should_Be_Blocked_And_Ledger_Unchanged()
    {
        var farmerId = await CreateFarmerWithDebtAsync("DQR");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 1_000_000, "req-dqr"));
        var confirmed = await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT1" });
        var before = await GetRowsAsync(farmerId);

        var paymentService = GetRequiredService<Arily.Finance.FarmerPayments.IFarmerPaymentAppService>();
        var ex = await Should.ThrowAsync<BusinessException>(() => paymentService.DeleteAsync(confirmed.FarmerPaymentId!.Value));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.FarmerPaymentLinkedToPaymentIntent);

        var after = await GetRowsAsync(farmerId);
        after.Count.ShouldBe(before.Count);
        after.Last().RunningBalance.ShouldBe(225_000);
        (await WithUnitOfWorkAsync(() => _paymentRepository.FindAsync(confirmed.FarmerPaymentId!.Value))).ShouldNotBeNull();
    }

    [Fact]
    public async Task Confirm_With_PaidAt_In_Future_Should_Throw()
    {
        var farmerId = await CreateFarmerWithDebtAsync("PAF");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-paf"));

        var ex = await Should.ThrowAsync<BusinessException>(() => _intentService.ConfirmAsync(intent.Id,
            new ConfirmFarmerPaymentIntentDto { PaidAt = DateTime.UtcNow.AddMinutes(30) }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentPaidAtOutOfRange);
        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);

        // Lệch đồng hồ trong 5 phút vẫn cho.
        var ok = await _intentService.ConfirmAsync(intent.Id,
            new ConfirmFarmerPaymentIntentDto { PaidAt = DateTime.UtcNow.AddMinutes(2) });
        ok.Status.ShouldBe(PaymentIntentStatus.Confirmed);
    }

    [Fact]
    public async Task Confirm_With_PaidAt_Before_Intent_Created_Should_Throw()
    {
        var farmerId = await CreateFarmerWithDebtAsync("PAB");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-pab"));

        var ex = await Should.ThrowAsync<BusinessException>(() => _intentService.ConfirmAsync(intent.Id,
            new ConfirmFarmerPaymentIntentDto { PaidAt = DateTime.UtcNow.AddDays(-1) }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentPaidAtOutOfRange);
        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Confirm_Repeated_With_Different_Input_Should_Still_Post_Ledger_Once()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C2");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 1_000_000, "req-c2"));

        var first = await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT111" });
        // Bấm lại / máy thứ hai xác nhận sau với tham chiếu và số tiền khác: nhánh trùng, không ghi thêm.
        var second = await _intentService.ConfirmAsync(intent.Id,
            new ConfirmFarmerPaymentIntentDto { BankReference = "FT222", PaidAmount = 200_000 });

        second.FarmerPaymentId.ShouldBe(first.FarmerPaymentId);
        second.PaidAmount.ShouldBe(1_000_000);

        var rows = await GetRowsAsync(farmerId);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Payment).ShouldBe(1);
        rows.Last().RunningBalance.ShouldBe(225_000);

        var payments = await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                (await _paymentRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)));
        payments.Count.ShouldBe(1);
    }

    [Fact]
    public async Task GetQr_After_Bank_Account_Changed_Should_Throw_BankAccountChanged()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C3");
        var account = await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-c3"));
        (await _intentService.GetQrAsync(intent.Id)).QrPayload.ShouldNotBeNullOrEmpty();

        await _accountService.UpdateAsync(account.Id, new UpdateFarmerBankAccountDto
        {
            BankBin = "970422",
            AccountNumber = "9876543210",
            AccountHolderName = "NGUYEN VAN A",
            IsActive = true
        });

        var ex = await Should.ThrowAsync<BusinessException>(() => _intentService.GetQrAsync(intent.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentBankAccountChanged);
    }

    [Fact]
    public async Task Create_Same_ClientRequestId_Twice_Should_Return_Existing_And_Not_Insert_Second()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C4");
        await _accountService.CreateAsync(NewAccount(farmerId));

        var a = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-c4"));
        var b = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-c4"));

        b.Id.ShouldBe(a.Id);
        b.PaymentRef.ShouldBe(a.PaymentRef);

        var intents = await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(
                (await _intentRepository.GetQueryableAsync()).Where(x => x.FarmerId == farmerId)));
        intents.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Confirm_After_Bank_Account_Changed_Should_Throw_And_Not_Post_Ledger()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C5");
        var account = await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-c5"));

        await _accountService.UpdateAsync(account.Id, new UpdateFarmerBankAccountDto
        {
            BankBin = "970422",
            AccountNumber = "9876543210",
            AccountHolderName = "NGUYEN VAN A",
            IsActive = true
        });

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT555" }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentBankAccountChangedBeforeConfirm);

        (await GetRowsAsync(farmerId)).Count(x => x.LedgerType == FarmerDebtLedgerType.Payment).ShouldBe(0);
        (await _intentService.GetAsync(intent.Id)).Status.ShouldBe(PaymentIntentStatus.Pending);
    }

    [Fact]
    public async Task Confirm_After_Bank_Account_Deactivated_Should_Throw()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C6");
        var account = await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-c6"));

        await _accountService.UpdateAsync(account.Id, new UpdateFarmerBankAccountDto
        {
            BankBin = account.BankBin,
            AccountNumber = AccountNumber,
            AccountHolderName = account.AccountHolderName,
            IsActive = false
        });

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT666" }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentBankAccountChangedBeforeConfirm);
    }

    [Fact]
    public async Task Confirm_With_Actual_Amount_Should_Post_Actual_Amount()
    {
        var farmerId = await CreateFarmerWithDebtAsync("C2");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 1_000_000, "req-c2"));

        await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { PaidAmount = 800_000 });

        var rows = await GetRowsAsync(farmerId);
        rows.Last().Amount.ShouldBe(-800_000);
        rows.Last().RunningBalance.ShouldBe(425_000);
    }

    [Fact]
    public async Task Expired_Intent_Cannot_Be_Confirmed()
    {
        var farmerId = await CreateFarmerWithDebtAsync("D1");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-d1"));

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _intentRepository.GetAsync(intent.Id);
            typeof(FarmerPaymentIntent).GetProperty(nameof(FarmerPaymentIntent.ExpiresAt))!
                .SetValue(entity, DateTime.UtcNow.AddMinutes(-1));
            await _intentRepository.UpdateAsync(entity);
        });

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentExpired);

        (await _intentService.GetAsync(intent.Id)).Status.ShouldBe(PaymentIntentStatus.Expired);
        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Cancelled_Intent_Cannot_Be_Confirmed()
    {
        var farmerId = await CreateFarmerWithDebtAsync("D2");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 500_000, "req-d2"));

        (await _intentService.CancelAsync(intent.Id)).Status.ShouldBe(PaymentIntentStatus.Cancelled);

        var ex = await Should.ThrowAsync<BusinessException>(
            () => _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentInvalidStatus);
        (await GetRowsAsync(farmerId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Receipt_Should_Contain_Amount_In_Words_And_Masked_Account()
    {
        var farmerId = await CreateFarmerWithDebtAsync("E1");
        await _accountService.CreateAsync(NewAccount(farmerId));
        var intent = await _intentService.CreateAsync(NewIntent(farmerId, 1_000_000, "req-e1"));

        // Chưa xác nhận thì chưa có biên nhận
        var ex = await Should.ThrowAsync<BusinessException>(() => _intentService.GetReceiptAsync(intent.Id));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.PaymentIntentNotConfirmed);

        await _intentService.ConfirmAsync(intent.Id, new ConfirmFarmerPaymentIntentDto { BankReference = "FT1" });
        var receipt = await _intentService.GetReceiptAsync(intent.Id);

        receipt.Code.ShouldBe(intent.PaymentRef);
        receipt.Amount.ShouldBe(1_000_000);
        receipt.AmountInWords.ShouldBe("Một triệu đồng");
        receipt.AccountNumberMasked.ShouldBe("****4567");
        receipt.FarmerName.ShouldBe("Nong dan E1");
        receipt.BankReference.ShouldBe("FT1");
    }

    [Fact]
    public async Task Other_Tenant_Should_Get_NotFound()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        Guid farmerId;
        Guid accountId;
        using (_currentTenant.Change(tenantA))
        {
            var farmer = new Farmer(Guid.NewGuid(), tenantA, "F-T-A", "Nong dan T", "0900000099");
            await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
            farmerId = farmer.Id;
            accountId = (await _accountService.CreateAsync(NewAccount(farmerId))).Id;
        }

        using (_currentTenant.Change(tenantB))
        {
            await Should.ThrowAsync<EntityNotFoundException>(() => _accountService.GetListAsync(farmerId));
            await Should.ThrowAsync<EntityNotFoundException>(() => _accountService.CreateAsync(NewAccount(farmerId)));
            await Should.ThrowAsync<EntityNotFoundException>(() => _accountService.SetDefaultAsync(accountId));
            await Should.ThrowAsync<EntityNotFoundException>(
                () => _intentService.CreateAsync(NewIntent(farmerId, 100_000, "req-t")));
        }
    }

    private static CreateFarmerBankAccountDto NewAccount(Guid farmerId, bool isDefault = false) => new()
    {
        FarmerId = farmerId,
        BankBin = "970436",
        AccountNumber = AccountNumber,
        AccountHolderName = "NGUYEN VAN A",
        IsDefault = isDefault
    };

    private static CreateFarmerPaymentIntentDto NewIntent(Guid farmerId, decimal amount, string requestId) => new()
    {
        FarmerId = farmerId,
        Amount = amount,
        ClientRequestId = requestId
    };

    private async Task<Guid> CreateFarmerAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "F-INT-" + suffix, "Nong dan " + suffix, "09100000" + suffix.Length);
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    /// <summary>Nông dân + đơn + phiếu cân: nợ 1.225.000 (100kg - 2kg bì x 12.500).</summary>
    private async Task<Guid> CreateFarmerWithDebtAsync(string suffix)
    {
        var farmerId = await CreateFarmerAsync(suffix);

        var session = new CollectionSession(Guid.NewGuid(), null, "S-INT-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmerId,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-INT-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

        await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-INT-" + suffix,
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        });

        return farmerId;
    }

    private Task<List<FarmerDebtLedger>> GetRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
        {
            var query = (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime);
            return await GetRequiredService<IAsyncQueryableExecuter>().ToListAsync(query);
        });
}
