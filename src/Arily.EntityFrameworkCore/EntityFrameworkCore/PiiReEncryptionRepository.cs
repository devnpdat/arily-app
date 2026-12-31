using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Privacy;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Arily.EntityFrameworkCore;

public class PiiReEncryptionRepository : IPiiReEncryptionRepository, ITransientDependency
{
    private static readonly string[] FarmerColumns = { "PhoneNumber", "Address", "Latitude", "Longitude" };
    private static readonly string[] CustomerColumns = { "PhoneNumber", "Address" };
    private static readonly string[] GardenColumns = { "Latitude", "Longitude", "BoundaryGeoJson" };

    private readonly IDbContextProvider<ArilyDbContext> _dbContextProvider;

    public PiiReEncryptionRepository(IDbContextProvider<ArilyDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public async Task<long> CountStaleAsync(PiiEncryptedTable table, string currentKeyId)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var (tableName, columns) = Describe(table);
        var prefix = CurrentPrefix(currentKeyId);

        // Tên bảng/cột lấy từ hằng số ở trên, không từ input; kid truyền bằng tham số.
        var sql = $"SELECT COUNT(*) AS \"Value\" FROM \"{tableName}\" WHERE {StaleCondition(columns, 0, 1)}";
        return await db.Database.SqlQueryRaw<long>(sql, prefix, prefix.Length).SingleAsync();
    }

    public async Task<(int Rewritten, Guid? LastId)> ReEncryptBatchAsync(
        PiiEncryptedTable table, string currentKeyId, Guid? afterId, int batchSize)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var (tableName, columns) = Describe(table);
        var prefix = CurrentPrefix(currentKeyId);

        // SQL thô: không qua bộ lọc tenant/soft-delete và không qua converter.
        var sql =
            $"SELECT \"Id\" AS \"Value\" FROM \"{tableName}\" " +
            $"WHERE \"Id\" > {{0}} AND ({StaleCondition(columns, 1, 2)}) " +
            "ORDER BY \"Id\" LIMIT {3}";
        var ids = await db.Database
            .SqlQueryRaw<Guid>(sql, afterId ?? Guid.Empty, prefix, prefix.Length, batchSize)
            .ToListAsync();
        if (ids.Count == 0)
            return (0, null);

        // Đọc qua converter (giải mã bằng khoá cũ trong ring), đánh dấu Modified để EF ghi lại qua converter
        // (mã hoá bằng khoá hiện tại). Giá trị trong model không đổi nên PhoneHash cũng không đổi.
        int rewritten;
        switch (table)
        {
            case PiiEncryptedTable.Farmers:
                rewritten = MarkModified(db, await db.Farmers.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync(), FarmerColumns);
                break;
            case PiiEncryptedTable.Customers:
                rewritten = MarkModified(db, await db.Customers.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync(), CustomerColumns);
                break;
            case PiiEncryptedTable.FarmerGardens:
                rewritten = MarkModified(db, await db.FarmerGardens.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync(), GardenColumns);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(table));
        }

        await db.SaveChangesAsync();
        return (rewritten, ids[^1]);
    }

    private static int MarkModified<TEntity>(ArilyDbContext db, List<TEntity> rows, string[] columns)
        where TEntity : class
    {
        foreach (var row in rows)
        {
            var entry = db.Entry(row);
            foreach (var column in columns)
                entry.Property(column).IsModified = true;
        }

        return rows.Count;
    }

    private static (string Table, string[] Columns) Describe(PiiEncryptedTable table) => table switch
    {
        PiiEncryptedTable.Farmers => (ArilyConsts.DbTablePrefix + "Farmers", FarmerColumns),
        PiiEncryptedTable.Customers => (ArilyConsts.DbTablePrefix + "Customers", CustomerColumns),
        PiiEncryptedTable.FarmerGardens => (ArilyConsts.DbTablePrefix + "FarmerGardens", GardenColumns),
        _ => throw new ArgumentOutOfRangeException(nameof(table))
    };

    private static string CurrentPrefix(string currentKeyId)
    {
        // Kid lấy từ PiiKeyRing (đã kiểm tra pattern khi dựng ring) và luôn đi vào SQL dưới dạng tham số.
        if (string.IsNullOrEmpty(currentKeyId) || currentKeyId.Contains(':'))
            throw new ArgumentException("Key id không hợp lệ.", nameof(currentKeyId));
        return PiiProtector.Prefix + currentKeyId + ":";
    }

    /// <summary>
    /// Có ít nhất một cột là bản mã (<c>enc:v1:</c>) mà không bắt đầu bằng <c>enc:v1:&lt;kid hiện tại&gt;:</c>.
    /// So khớp bằng SUBSTR thay vì LIKE vì kid được phép chứa '_' (ký tự đại diện của LIKE).
    /// Bản rõ (chưa mã hoá) không thuộc job này, do <see cref="PiiDataSeedContributor"/> xử lý.
    /// </summary>
    private static string StaleCondition(string[] columns, int prefixParam, int lengthParam) =>
        string.Join(" OR ", columns.Select(c =>
            $"(\"{c}\" IS NOT NULL AND CAST(\"{c}\" AS TEXT) LIKE 'enc:v1:%' " +
            $"AND SUBSTR(CAST(\"{c}\" AS TEXT), 1, {{{lengthParam}}}) <> {{{prefixParam}}})"));
}
