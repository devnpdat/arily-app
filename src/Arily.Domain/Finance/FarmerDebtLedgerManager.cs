using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Uow;

namespace Arily.Finance;

/// <summary>
/// Ghi sổ công nợ nông dân.
/// Quy ước dấu (theo comment của <see cref="FarmerDebtLedger"/>): công nợ = số tiền thương lái còn phải trả nông dân.
/// Dương = nợ tăng, âm = nợ giảm. Công nợ = Purchase - Advance - LossAdjustment - Payment.
/// Người gọi <see cref="PostAsync"/> luôn truyền số tiền DƯƠNG (độ lớn); manager tự gán dấu theo loại:
/// Purchase, DisputeAdjustment = +amount; Advance, LossAdjustment, Payment, Return = -amount
/// (Return: giả định là trả hàng lại cho nông dân nên nợ giảm; chưa có luồng nào gọi).
/// RunningBalance = số dư của dòng được ghi sổ GẦN NHẤT của nông dân theo THỨ TỰ GHI SỔ
/// (CreationTime giảm dần, rồi Id giảm dần) + Amount đã mang dấu.
/// TransactionDate chỉ dùng để hiển thị/báo cáo, không ảnh hưởng số dư: nhập phiếu lùi ngày vẫn cộng dồn vào số dư hiện tại.
/// Chống trùng: đã có dòng cùng (FarmerId, LedgerType, ReferenceNo) thì trả dòng cũ, không ghi thêm.
/// Chống ghi trùng khi đồng thời dựa vào unique index (TenantId, FarmerId, LedgerType, ReferenceNo).
/// </summary>
public class FarmerDebtLedgerManager : DomainService
{
    public const string ReversalPrefix = "REV-";

    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly IRepository<FarmerDebtLedger, Guid> _repository;
    private readonly IAbpDistributedLock _distributedLock;

    public FarmerDebtLedgerManager(
        IRepository<FarmerDebtLedger, Guid> repository,
        IAbpDistributedLock distributedLock)
    {
        _repository = repository;
        _distributedLock = distributedLock;
    }

    private string LockName(Guid farmerId) => $"FarmerDebt:{CurrentTenant.Id}:{farmerId}";

    /// <summary>
    /// Lấy khoá ghi sổ của nông dân. Có UoW hiện tại: khoá được GIỮ tới khi UoW dispose (sau commit hoặc rollback),
    /// để request khác chỉ vào được khi dữ liệu của request này đã commit. Gọi lại cùng nông dân trong cùng UoW
    /// thì không lấy lần 2 (reentrant). Không có UoW: chỉ kiểm tra lấy được khoá rồi nhả ngay (không có gì để giữ).
    /// Hết 10 giây không lấy được: ném <see cref="ArilyDomainErrorCodes.DebtLedgerBusy"/>.
    /// </summary>
    public async Task AcquireFarmerLockAsync(Guid farmerId)
    {
        await using var scoped = await AcquireScopedAsync(farmerId);
    }

    private async Task<IAsyncDisposable> AcquireScopedAsync(Guid farmerId)
    {
        var uow = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;
        var key = LockName(farmerId);

        if (uow != null && uow.Items.ContainsKey(key))
            return NoopDisposable.Instance;

        var handle = await _distributedLock.TryAcquireAsync(key, LockTimeout);
        if (handle == null)
            throw new BusinessException(ArilyDomainErrorCodes.DebtLedgerBusy);

        if (uow == null)
            return handle;

        uow.Items[key] = handle;
        uow.Disposed += (_, _) =>
        {
            // Event đồng bộ; nhả khoá sau commit/rollback. Lỗi nhả khoá chỉ ghi log (khoá tự hết hạn).
            try
            {
                handle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Release lock {LockKey} failed", key);
            }
        };
        return NoopDisposable.Instance;
    }

    private sealed class NoopDisposable : IAsyncDisposable
    {
        public static readonly NoopDisposable Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public async Task<FarmerDebtLedger> PostAsync(
        Guid farmerId,
        FarmerDebtLedgerType ledgerType,
        decimal amount,
        Guid? purchaseOrderId,
        string referenceNo,
        DateTime transactionDate,
        string? note = null,
        Guid? sourceWeighingTicketId = null)
    {
        Check.NotNullOrWhiteSpace(referenceNo, nameof(referenceNo));

        var magnitude = VndMoney.Round(amount);
        if (magnitude <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.DebtLedgerAmountMustBePositive);

        await using var handle = await AcquireScopedAsync(farmerId);

        var existing = await FindAsync(farmerId, ledgerType, referenceNo);
        if (existing != null)
            return existing;

        var signed = ledgerType is FarmerDebtLedgerType.Purchase or FarmerDebtLedgerType.DisputeAdjustment
            ? magnitude
            : -magnitude;

        return await InsertAsync(farmerId, ledgerType, signed, purchaseOrderId, referenceNo, transactionDate, note, sourceWeighingTicketId);
    }

    /// <summary>
    /// Đảo dòng sổ gốc (dùng khi xoá chứng từ): ghi 1 dòng <see cref="FarmerDebtLedgerType.Reversal"/>
    /// với Amount = -Amount gốc, ReferenceNo = "REV-" + referenceNo. Idempotent.
    /// Trả null nếu không có dòng gốc.
    /// </summary>
    public async Task<FarmerDebtLedger?> ReverseAsync(
        Guid farmerId,
        FarmerDebtLedgerType ledgerType,
        string referenceNo,
        string? reason = null)
    {
        Check.NotNullOrWhiteSpace(referenceNo, nameof(referenceNo));

        await using var handle = await AcquireScopedAsync(farmerId);

        var original = await FindAsync(farmerId, ledgerType, referenceNo);
        if (original == null)
            return null;

        var reversalRef = ReversalPrefix + referenceNo;
        var existing = await FindAsync(farmerId, FarmerDebtLedgerType.Reversal, reversalRef);
        if (existing != null)
            return existing;

        return await InsertAsync(
            farmerId,
            FarmerDebtLedgerType.Reversal,
            -original.Amount,
            original.PurchaseOrderId,
            reversalRef,
            Clock.Now,
            string.IsNullOrWhiteSpace(reason) ? $"Đảo {ledgerType} {referenceNo}" : reason,
            original.SourceWeighingTicketId);
    }

    private async Task<FarmerDebtLedger?> FindAsync(Guid farmerId, FarmerDebtLedgerType ledgerType, string referenceNo)
    {
        var query = await _repository.GetQueryableAsync();
        return await AsyncExecuter.FirstOrDefaultAsync(query.Where(x =>
            x.FarmerId == farmerId && x.LedgerType == ledgerType && x.ReferenceNo == referenceNo));
    }

    private async Task<FarmerDebtLedger> InsertAsync(
        Guid farmerId,
        FarmerDebtLedgerType ledgerType,
        decimal signedAmount,
        Guid? purchaseOrderId,
        string referenceNo,
        DateTime transactionDate,
        string? note,
        Guid? sourceWeighingTicketId)
    {
        var query = await _repository.GetQueryableAsync();

        var lastBalance = await AsyncExecuter.FirstOrDefaultAsync(
            query
                .Where(x => x.FarmerId == farmerId)
                .OrderByDescending(x => x.CreationTime)
                .ThenByDescending(x => x.Id)
                .Select(x => x.RunningBalance));

        var ledger = new FarmerDebtLedger(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            farmerId,
            ledgerType,
            signedAmount,
            lastBalance + signedAmount,
            transactionDate)
        {
            PurchaseOrderId = purchaseOrderId,
            ReferenceNo = referenceNo,
            SourceWeighingTicketId = sourceWeighingTicketId,
            Note = note
        };

        return await _repository.InsertAsync(ledger, autoSave: true);
    }
}
