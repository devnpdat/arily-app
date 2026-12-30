using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Privacy;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Arily.EntityFrameworkCore;

public class PiiDataMigrator : IPiiDataMigrator, ITransientDependency
{
    private readonly IDbContextProvider<ArilyDbContext> _dbContextProvider;

    public PiiDataMigrator(IDbContextProvider<ArilyDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public async Task<(int Rewritten, Guid? LastId)> RewriteFarmersBatchAsync(Guid? afterId, int batchSize)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var ids = await SelectIdsAsync(db, ArilyConsts.DbTablePrefix + "Farmers", afterId, batchSize);
        if (ids.Count == 0)
            return (0, null);

        var rows = await db.Farmers.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync();
        foreach (var row in rows)
        {
            // Giá trị trong model không đổi (đọc thô = rõ) nên phải đánh dấu Modified để EF ghi lại qua converter.
            var entry = db.Entry(row);
            row.PhoneHash = PiiPhone.ComputeHash(row.PhoneNumber);
            entry.Property(x => x.PhoneNumber).IsModified = true;
            entry.Property(x => x.Address).IsModified = true;
            entry.Property(x => x.PhoneHash).IsModified = true;
        }

        await db.SaveChangesAsync();
        return (rows.Count, ids[^1]);
    }

    public async Task<(int Rewritten, Guid? LastId)> RewriteCustomersBatchAsync(Guid? afterId, int batchSize)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var ids = await SelectIdsAsync(db, ArilyConsts.DbTablePrefix + "Customers", afterId, batchSize);
        if (ids.Count == 0)
            return (0, null);

        var rows = await db.Customers.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync();
        foreach (var row in rows)
        {
            var entry = db.Entry(row);
            row.PhoneHash = PiiPhone.ComputeHash(row.PhoneNumber);
            entry.Property(x => x.PhoneNumber).IsModified = true;
            entry.Property(x => x.Address).IsModified = true;
            entry.Property(x => x.PhoneHash).IsModified = true;
        }

        await db.SaveChangesAsync();
        return (rows.Count, ids[^1]);
    }

    /// <summary>Chọn Id các dòng còn dạng rõ hoặc thiếu PhoneHash. SQL thô nên không bị bộ lọc tenant/soft-delete và không đi qua converter.</summary>
    private static async Task<List<Guid>> SelectIdsAsync(ArilyDbContext db, string table, Guid? afterId, int batchSize)
    {
        // Tên bảng lấy từ hằng số, không từ input. Giá trị truyền bằng tham số.
        var sql =
            $"SELECT \"Id\" AS \"Value\" FROM \"{table}\" " +
            "WHERE \"Id\" > {0} AND (" +
            "(\"PhoneNumber\" IS NOT NULL AND \"PhoneNumber\" <> '' AND \"PhoneNumber\" NOT LIKE 'enc:v1:%') OR " +
            "(\"Address\" IS NOT NULL AND \"Address\" <> '' AND \"Address\" NOT LIKE 'enc:v1:%') OR " +
            "(\"PhoneNumber\" IS NOT NULL AND \"PhoneNumber\" <> '' AND \"PhoneHash\" IS NULL)) " +
            "ORDER BY \"Id\" " +
            "LIMIT {1}";

        return await db.Database
            .SqlQueryRaw<Guid>(sql, afterId ?? Guid.Empty, batchSize)
            .ToListAsync();
    }
}
