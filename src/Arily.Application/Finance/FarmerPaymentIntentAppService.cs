using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance.FarmerPaymentIntents;
using Arily.Finance.VietQr;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Arily.Finance;

/// <summary>
/// Trả tiền nông dân bằng QR (bản nhẹ). Hệ thống không giữ/chi hộ tiền: chỉ sinh chuỗi QR,
/// thương lái tự chuyển khoản rồi xác nhận. Chỉ xác nhận mới ghi sổ công nợ.
/// Không ghi số tài khoản vào log/exception.
/// </summary>
[RemoteService(IsEnabled = false)]
public class FarmerPaymentIntentAppService : ArilyAppService, IFarmerPaymentIntentAppService
{
    public static readonly TimeSpan DefaultExpiry = TimeSpan.FromHours(24);

    private static readonly System.Globalization.CultureInfo Vi = new("vi-VN");

    private const string Base36 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    private readonly IRepository<FarmerPaymentIntent, Guid> _intentRepository;
    private readonly IRepository<FarmerBankAccount, Guid> _accountRepository;
    private readonly IRepository<FarmerPayment, Guid> _paymentRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;

    public FarmerPaymentIntentAppService(
        IRepository<FarmerPaymentIntent, Guid> intentRepository,
        IRepository<FarmerBankAccount, Guid> accountRepository,
        IRepository<FarmerPayment, Guid> paymentRepository,
        IRepository<FarmerDebtLedger, Guid> ledgerRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        FarmerDebtLedgerManager debtLedgerManager)
    {
        _intentRepository = intentRepository;
        _accountRepository = accountRepository;
        _paymentRepository = paymentRepository;
        _ledgerRepository = ledgerRepository;
        _farmerRepository = farmerRepository;
        _orderRepository = orderRepository;
        _debtLedgerManager = debtLedgerManager;
    }

    public async Task<FarmerPaymentIntentDto> CreateAsync(CreateFarmerPaymentIntentDto input)
    {
        var farmer = await _farmerRepository.FindAsync(input.FarmerId);
        if (farmer == null)
            throw new EntityNotFoundException(typeof(Farmer), input.FarmerId);

        if (input.PurchaseOrderId.HasValue)
        {
            var orderFarmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_orderRepository, AsyncExecuter, input.PurchaseOrderId.Value);
            if (orderFarmerId == null)
                throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentOrderNotFound);
            if (orderFarmerId.Value != input.FarmerId)
                throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentOrderFarmerMismatch);
        }

        await _debtLedgerManager.AcquireFarmerLockAsync(input.FarmerId);

        var amount = VndMoney.Round(input.Amount);

        // Tìm theo ClientRequestId (không lọc farmer) để phát hiện dùng lại mã cho yêu cầu khác.
        var existing = await FindByClientRequestIdAsync(input.ClientRequestId);
        if (existing != null)
            return ToDto(EnsureSameRequest(existing, input, amount));

        if (amount <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentAmountMustBePositive);
        await EnsureNotAboveDebtAsync(input.FarmerId, amount);

        var account = await ResolveAccountAsync(input.FarmerId, input.BankAccountId);

        var paymentRef = NewPaymentRef();
        // Chỉ để kiểm tra BIN / số TK / số tiền hợp lệ; chuỗi QR không được lưu.
        VietQrPayloadBuilder.Build(account.BankBin, account.AccountNumber, amount, paymentRef);
        var snapshot = JsonSerializer.Serialize(new AccountSnapshot(account.BankBin, account.AccountNumberLast4, account.AccountHolderName));

        var intent = new FarmerPaymentIntent(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.FarmerId,
            input.PurchaseOrderId,
            account.Id,
            snapshot,
            amount,
            paymentRef,
            Clock.Now.Add(DefaultExpiry),
            input.ClientRequestId);

        // Insert trong UoW riêng: nếu trùng unique index (đua nhau) thì UoW ngoài không bị hỏng.
        try
        {
            using var uow = UnitOfWorkManager.Begin(new AbpUnitOfWorkOptions(), requiresNew: true);
            await _intentRepository.InsertAsync(intent, autoSave: true);
            await uow.CompleteAsync();
        }
        catch (Exception ex) when (IsDbUpdateException(ex))
        {
            var winner = await FindByClientRequestIdAsync(input.ClientRequestId);
            if (winner == null)
                throw;
            return ToDto(EnsureSameRequest(winner, input, amount));
        }

        return ToDto(intent);
    }

    public async Task<FarmerPaymentIntentDto> GetAsync(Guid id)
    {
        // Chỉ đọc: Expired chỉ tính trong DTO, không ghi DB.
        var intent = await _intentRepository.GetAsync(id);
        return ToDto(intent);
    }

    public async Task<FarmerPaymentIntentQrDto> GetQrAsync(Guid id)
    {
        var intent = await _intentRepository.GetAsync(id);
        if (intent.IsExpiredAt(Clock.Now) || intent.Status == PaymentIntentStatus.Expired)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentExpired);
        if (intent.Status != PaymentIntentStatus.Pending)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentInvalidStatus).WithData("Status", intent.Status);

        var account = await _accountRepository.FindAsync(intent.BankAccountId);
        var snapshot = ReadSnapshot(intent);
        // Tài khoản đã bị đổi/xoá/ngừng dùng sau khi tạo lệnh: không dựng QR sang tài khoản khác.
        if (account == null || IsAccountChanged(account, snapshot))
            throw new BusinessException(ArilyDomainErrorCodes.PaymentBankAccountChanged);

        var qr = VietQrPayloadBuilder.Build(account.BankBin, account.AccountNumber, intent.Amount, intent.PaymentRef);
        return new FarmerPaymentIntentQrDto
        {
            IntentId = intent.Id,
            PaymentRef = intent.PaymentRef,
            Amount = intent.Amount,
            AmountInWords = VndAmountInWords.Read(intent.Amount),
            QrPayload = qr,
            ExpiresAt = intent.ExpiresAt,
            BankName = VietQrBankCatalog.Find(snapshot.Bin)?.ShortName,
            AccountNumberLast4 = snapshot.Last4,
            AccountHolderName = snapshot.Holder
        };
    }

    private async Task<FarmerPaymentIntent?> FindByClientRequestIdAsync(string clientRequestId)
    {
        var query = await _intentRepository.GetQueryableAsync();
        return await AsyncExecuter.FirstOrDefaultAsync(query.Where(x => x.ClientRequestId == clientRequestId));
    }

    /// <summary>Cùng ClientRequestId phải là cùng yêu cầu: khác farmer / số tiền / tài khoản / đơn mua thì báo xung đột.</summary>
    private static FarmerPaymentIntent EnsureSameRequest(FarmerPaymentIntent existing, CreateFarmerPaymentIntentDto input, decimal amount)
    {
        if (existing.FarmerId != input.FarmerId
            || existing.Amount != amount
            || existing.PurchaseOrderId != input.PurchaseOrderId
            || (input.BankAccountId.HasValue && existing.BankAccountId != input.BankAccountId.Value))
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentClientRequestConflict);
        return existing;
    }

    // Application không tham chiếu EF Core nên nhận diện theo tên kiểu trong chuỗi InnerException.
    private static bool IsDbUpdateException(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e.GetType().Name == "DbUpdateException")
                return true;
        return false;
    }

    /// <summary>Ghi Expired trong UoW riêng, vì sau đó ConfirmAsync ném lỗi làm UoW chính rollback.</summary>
    private async Task MarkExpiredAsync(Guid id)
    {
        using var uow = UnitOfWorkManager.Begin(new AbpUnitOfWorkOptions(), requiresNew: true);
        var fresh = await _intentRepository.GetAsync(id);
        if (fresh.MarkExpiredIfDue(Clock.Now))
            await _intentRepository.UpdateAsync(fresh, autoSave: true);
        await uow.CompleteAsync();
    }

    public async Task<FarmerPaymentIntentDto> ConfirmAsync(Guid id, ConfirmFarmerPaymentIntentDto input)
    {
        var farmerId = await FindFarmerIdAsync(id);

        // Khoá nông dân (giữ tới sau commit) rồi mới đọc lại intent: bấm đôi / 2 máy cùng lúc thấy kết quả của nhau.
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);
        var intent = await _intentRepository.GetAsync(id);

        if (intent.Status == PaymentIntentStatus.Confirmed)
            return ToDto(intent);

        var now = Clock.Now;
        if (intent.IsExpiredAt(now))
        {
            await MarkExpiredAsync(id);
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentExpired);
        }

        var paidAmount = VndMoney.Round(input.PaidAmount ?? intent.Amount);
        if (paidAmount <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentAmountMustBePositive);

        // Pending quá hạn: Confirm() ném PaymentIntentExpired; Cancelled/Expired: PaymentIntentInvalidStatus.
        if (intent.Status == PaymentIntentStatus.Pending && now < intent.ExpiresAt)
        {
            // Tài khoản đã đổi/ngừng dùng từ lúc tạo lệnh: không ghi sổ, để người dùng kiểm tra tiền đã vào đâu.
            var account = await _accountRepository.FindAsync(intent.BankAccountId);
            if (IsAccountChanged(account, ReadSnapshot(intent)))
                throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentBankAccountChangedBeforeConfirm);
            await EnsureNotAboveDebtAsync(intent.FarmerId, paidAmount);
        }

        var paidAt = input.PaidAt ?? now;
        // Giờ nhận tiền phải nằm trong [lúc tạo lệnh, bây giờ + 5 phút lệch đồng hồ].
        if (paidAt < intent.CreationTime || paidAt > now.AddMinutes(5))
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentPaidAtOutOfRange);
        var refNo = $"PQR-{intent.Id:N}";

        var payment = new FarmerPayment(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            intent.FarmerId,
            intent.PurchaseOrderId,
            paidAmount,
            PaymentMethod.VietQr,
            paidAt,
            input.BankReference,
            paidAmount != intent.Amount
                ? $"Trả qua QR {intent.PaymentRef}. QR {intent.Amount.ToString("N0", Vi)}đ, thực nhận {paidAmount.ToString("N0", Vi)}đ"
                : $"Trả qua QR {intent.PaymentRef}")
        {
            ClientRequestId = refNo
        };

        // Kiểm tra trạng thái/hạn trước khi ghi bất cứ thứ gì.
        intent.Confirm(now, CurrentUser.Id, paidAmount, paidAt, input.BankReference, payment.Id);

        await _paymentRepository.InsertAsync(payment);
        await _debtLedgerManager.PostAsync(
            payment.FarmerId,
            FarmerDebtLedgerType.Payment,
            payment.Amount,
            payment.PurchaseOrderId,
            refNo,
            payment.PaidAt,
            $"Thanh toán QR {intent.PaymentRef}");
        await _intentRepository.UpdateAsync(intent, autoSave: true);

        return ToDto(intent);
    }

    public async Task<FarmerPaymentIntentDto> CancelAsync(Guid id)
    {
        var farmerId = await FindFarmerIdAsync(id);
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId);

        var intent = await _intentRepository.GetAsync(id);
        if (intent.Status == PaymentIntentStatus.Cancelled)
            return ToDto(intent);

        if (intent.IsExpiredAt(Clock.Now))
        {
            // Đã quá hạn: ghi Expired rồi trả về, không coi là lỗi.
            await MarkExpiredAsync(id);
            intent = await _intentRepository.GetAsync(id);
            return ToDto(intent);
        }

        intent.Cancel();
        await _intentRepository.UpdateAsync(intent, autoSave: true);
        return ToDto(intent);
    }

    public async Task<PaymentReceiptDto> GetReceiptAsync(Guid id)
    {
        var intent = await _intentRepository.GetAsync(id);
        if (intent.Status != PaymentIntentStatus.Confirmed)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentNotConfirmed);

        var farmer = await _farmerRepository.GetAsync(intent.FarmerId);
        var snapshot = ReadSnapshot(intent);
        var amount = intent.PaidAmount ?? intent.Amount;

        return new PaymentReceiptDto
        {
            Code = intent.PaymentRef,
            IntentId = intent.Id,
            PaidAt = intent.PaidAt ?? intent.ConfirmedAt ?? intent.CreationTime,
            FarmerId = farmer.Id,
            FarmerName = farmer.FullName,
            Amount = amount,
            AmountInWords = VndAmountInWords.Read(amount),
            BankName = VietQrBankCatalog.Find(snapshot.Bin)?.ShortName,
            AccountNumberMasked = Mask(snapshot.Last4),
            AccountHolderName = snapshot.Holder,
            BankReference = intent.BankReference,
            ConfirmedByUserId = intent.ConfirmedByUserId
        };
    }

    private async Task<Guid> FindFarmerIdAsync(Guid intentId)
    {
        var query = await _intentRepository.GetQueryableAsync();
        var farmerId = await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.Id == intentId).Select(x => (Guid?)x.FarmerId));
        if (farmerId == null)
            throw new EntityNotFoundException(typeof(FarmerPaymentIntent), intentId);
        return farmerId.Value;
    }

    private async Task<FarmerBankAccount> ResolveAccountAsync(Guid farmerId, Guid? bankAccountId)
    {
        var query = await _accountRepository.GetQueryableAsync();

        if (bankAccountId.HasValue)
        {
            var chosen = await AsyncExecuter.FirstOrDefaultAsync(
                query.Where(x => x.Id == bankAccountId.Value && x.FarmerId == farmerId));
            if (chosen == null)
                throw new EntityNotFoundException(typeof(FarmerBankAccount), bankAccountId.Value);
            if (!chosen.IsActive)
                throw new BusinessException(ArilyDomainErrorCodes.FarmerBankAccountInactive);
            return chosen;
        }

        var account = await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.FarmerId == farmerId && x.IsActive)
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.CreationTime)
                .ThenBy(x => x.Id));
        if (account == null)
            throw new BusinessException(ArilyDomainErrorCodes.FarmerBankAccountRequired);
        return account;
    }

    /// <summary>Số nợ còn phải trả = RunningBalance của dòng sổ gần nhất (cùng cách chọn với FarmerDebtLedgerManager).</summary>
    private async Task EnsureNotAboveDebtAsync(Guid farmerId, decimal amount)
    {
        var query = await _ledgerRepository.GetQueryableAsync();
        var balance = await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.FarmerId == farmerId)
                .OrderByDescending(x => x.CreationTime)
                .ThenByDescending(x => x.Id)
                .Select(x => x.RunningBalance));
        if (amount > balance)
            throw new BusinessException(ArilyDomainErrorCodes.PaymentIntentAmountExceedsDebt)
                .WithData("Debt", balance);
    }

    /// <summary>AR + 12 ký tự base36 ngẫu nhiên (≤ 25, chỉ A-Z0-9, không chứa PII).</summary>
    private static string NewPaymentRef()
    {
        var bytes = RandomNumberGenerator.GetBytes(12);
        var chars = bytes.Select(b => Base36[b % Base36.Length]).ToArray();
        return "AR" + new string(chars);
    }

    private static string Mask(string last4) => "****" + last4;

    private static bool IsAccountChanged(FarmerBankAccount? account, AccountSnapshot snapshot) =>
        account == null || !account.IsActive
        || account.BankBin != snapshot.Bin || account.AccountNumberLast4 != snapshot.Last4;

    private static AccountSnapshot ReadSnapshot(FarmerPaymentIntent intent) =>
        JsonSerializer.Deserialize<AccountSnapshot>(intent.AccountSnapshotJson)!;

    private FarmerPaymentIntentDto ToDto(FarmerPaymentIntent x)
    {
        var snapshot = ReadSnapshot(x);
        return new FarmerPaymentIntentDto
        {
            Id = x.Id,
            FarmerId = x.FarmerId,
            PurchaseOrderId = x.PurchaseOrderId,
            PaymentRef = x.PaymentRef,
            Amount = x.Amount,
            Status = x.IsExpiredAt(Clock.Now) ? PaymentIntentStatus.Expired : x.Status,
            ExpiresAt = x.ExpiresAt,
            ConfirmedAt = x.ConfirmedAt,
            PaidAmount = x.PaidAmount,
            FarmerPaymentId = x.FarmerPaymentId,
            BankName = VietQrBankCatalog.Find(snapshot.Bin)?.ShortName,
            AccountNumberMasked = Mask(snapshot.Last4),
            AccountHolderName = snapshot.Holder
        };
    }

    private sealed record AccountSnapshot(string Bin, string Last4, string Holder);
}
