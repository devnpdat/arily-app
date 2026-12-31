using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace Arily.Privacy;

public sealed class PiiReEncryptionResult
{
    public PiiReEncryptionResult(bool dryRun, string currentKeyId, IReadOnlyDictionary<PiiEncryptedTable, long> counts)
    {
        DryRun = dryRun;
        CurrentKeyId = currentKeyId;
        Counts = counts;
    }

    public bool DryRun { get; }

    public string CurrentKeyId { get; }

    /// <summary>Dry-run: số bản ghi cần mã hoá lại. Chạy thật: số bản ghi đã mã hoá lại.</summary>
    public IReadOnlyDictionary<PiiEncryptedTable, long> Counts { get; }

    public long Total => Counts.Values.Sum();
}

/// <summary>
/// Mã hoá lại PII đang mang kid cũ (khoá trong ARILY_PII_ENC_KEYS_RETIRED) sang khoá hiện tại, để sau đó gỡ được khoá cũ.
/// Duyệt theo lô (Id tăng dần, mỗi lô một transaction), mọi tenant, kể cả bản ghi đã xoá mềm.
/// Idempotent: bản ghi đã mang kid hiện tại không bị chọn lại. Blind index (PhoneHash) giữ nguyên.
/// Log chỉ có tên bảng, kid và số lượng; không bao giờ log giá trị PII hay khoá.
/// </summary>
public class PiiReEncryptionService : DomainService
{
    public const int DefaultBatchSize = 500;
    public const int MaxBatchSize = 10_000;

    private static readonly PiiEncryptedTable[] Tables =
        { PiiEncryptedTable.Farmers, PiiEncryptedTable.Customers, PiiEncryptedTable.FarmerGardens };

    private readonly IPiiReEncryptionRepository _repository;
    private readonly PiiKeyRing _keyRing;
    private readonly IUnitOfWorkManager _uowManager;

    public PiiReEncryptionService(
        IPiiReEncryptionRepository repository,
        PiiKeyRing keyRing,
        IUnitOfWorkManager uowManager)
    {
        _repository = repository;
        _keyRing = keyRing;
        _uowManager = uowManager;
    }

    public virtual async Task<PiiReEncryptionResult> RunAsync(
        bool dryRun, int batchSize = DefaultBatchSize, CancellationToken cancellationToken = default)
    {
        if (batchSize < 1 || batchSize > MaxBatchSize)
            throw new ArgumentOutOfRangeException(nameof(batchSize), $"Batch size phải từ 1 đến {MaxBatchSize}.");

        var kid = _keyRing.CurrentKeyId;
        var counts = new Dictionary<PiiEncryptedTable, long>();

        Logger.LogInformation(
            "Mã hoá lại PII sang kid {KeyId} ({Mode}, batch {BatchSize}).",
            kid, dryRun ? "dry-run" : "ghi thật", batchSize);

        foreach (var table in Tables)
        {
            cancellationToken.ThrowIfCancellationRequested();
            counts[table] = dryRun
                ? await CountAsync(table, kid)
                : await ReEncryptTableAsync(table, kid, batchSize, cancellationToken);

            Logger.LogInformation(
                dryRun ? "{Table}: {Count} bản ghi cần mã hoá lại." : "{Table}: đã mã hoá lại {Count} bản ghi.",
                table, counts[table]);
        }

        var result = new PiiReEncryptionResult(dryRun, kid, counts);
        Logger.LogInformation(
            dryRun ? "Dry-run xong: tổng {Total} bản ghi cần mã hoá lại." : "Xong: tổng {Total} bản ghi đã mã hoá lại.",
            result.Total);
        return result;
    }

    private async Task<long> CountAsync(PiiEncryptedTable table, string kid)
    {
        using var uow = _uowManager.Begin(requiresNew: true, isTransactional: false);
        var count = await _repository.CountStaleAsync(table, kid);
        await uow.CompleteAsync();
        return count;
    }

    private async Task<long> ReEncryptTableAsync(
        PiiEncryptedTable table, string kid, int batchSize, CancellationToken cancellationToken)
    {
        long total = 0;
        Guid? after = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int rewritten;
            Guid? last;
            using (var uow = _uowManager.Begin(requiresNew: true, isTransactional: true))
            {
                (rewritten, last) = await _repository.ReEncryptBatchAsync(table, kid, after, batchSize);
                await uow.CompleteAsync();
            }

            if (last == null)
                return total;

            total += rewritten;
            after = last;
            Logger.LogDebug("{Table}: lô {Count} bản ghi, cộng dồn {Total}.", table, rewritten, total);
        }
    }
}
