using System;
using System.Globalization;
using Arily.Privacy;

namespace Arily.DbMigrator;

/// <summary>
/// Tham số dòng lệnh của DbMigrator. Không có tham số: chạy migration + seed như cũ.
/// <c>--reencrypt-pii [--dry-run] [--batch-size N]</c>: CHỈ chạy job mã hoá lại PII sang khoá hiện tại (không migrate).
/// </summary>
public sealed class DbMigratorCommand
{
    public const string ReEncryptPiiFlag = "--reencrypt-pii";
    public const string DryRunFlag = "--dry-run";
    public const string BatchSizeFlag = "--batch-size";

    public bool ReEncryptPii { get; private init; }

    public bool DryRun { get; private init; }

    public int BatchSize { get; private init; } = PiiReEncryptionService.DefaultBatchSize;

    /// <summary>Bỏ các cờ của lớp này (và giá trị của <see cref="BatchSizeFlag"/>), giữ phần còn lại cho IConfiguration.</summary>
    public static string[] StripOwnArgs(string[] args)
    {
        var rest = new System.Collections.Generic.List<string>(args.Length);
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is ReEncryptPiiFlag or DryRunFlag)
                continue;
            if (args[i] == BatchSizeFlag)
            {
                i++;
                continue;
            }

            rest.Add(args[i]);
        }

        return rest.ToArray();
    }

    public static DbMigratorCommand Parse(string[] args)
    {
        var reEncrypt = false;
        var dryRun = false;
        int? batchSize = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case ReEncryptPiiFlag:
                    reEncrypt = true;
                    break;
                case DryRunFlag:
                    dryRun = true;
                    break;
                case BatchSizeFlag:
                    if (i + 1 >= args.Length
                        || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var size)
                        || size < 1 || size > PiiReEncryptionService.MaxBatchSize)
                    {
                        throw new ArgumentException(
                            $"{BatchSizeFlag} cần một số nguyên từ 1 đến {PiiReEncryptionService.MaxBatchSize}.");
                    }

                    batchSize = size;
                    i++;
                    break;
            }
        }

        if (!reEncrypt && (dryRun || batchSize != null))
            throw new ArgumentException($"{DryRunFlag} và {BatchSizeFlag} chỉ dùng kèm {ReEncryptPiiFlag}.");

        return new DbMigratorCommand
        {
            ReEncryptPii = reEncrypt,
            DryRun = dryRun,
            BatchSize = batchSize ?? PiiReEncryptionService.DefaultBatchSize
        };
    }
}
