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
        var ids = await SelectIdsAsync(db, ArilyConsts.DbTablePrefix + "Farmers", afterId, batchSize, FarmerPlainCondition);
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
            entry.Property(x => x.Latitude).IsModified = true;
            entry.Property(x => x.Longitude).IsModified = true;
        }

        await db.SaveChangesAsync();
        return (rows.Count, ids[^1]);
    }

    public async Task<(int Rewritten, Guid? LastId)> RewriteCustomersBatchAsync(Guid? afterId, int batchSize)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var ids = await SelectIdsAsync(db, ArilyConsts.DbTablePrefix + "Customers", afterId, batchSize, CustomerPlainCondition);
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

    public async Task<(int Rewritten, Guid? LastId)> RewriteGardensBatchAsync(Guid? afterId, int batchSize)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var ids = await SelectIdsAsync(db, ArilyConsts.DbTablePrefix + "FarmerGardens", afterId, batchSize, GardenPlainCondition);
        if (ids.Count == 0)
            return (0, null);

        var rows = await db.FarmerGardens.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync();
        foreach (var row in rows)
        {
            // Giá trị trong model không đổi (đọc thô = rõ) nên đánh dấu Modified để EF ghi lại qua converter.
            var entry = db.Entry(row);
            entry.Property(x => x.Latitude).IsModified = true;
            entry.Property(x => x.Longitude).IsModified = true;
            entry.Property(x => x.BoundaryGeoJson).IsModified = true;
        }

        await db.SaveChangesAsync();
        return (rows.Count, ids[^1]);
    }

    private const string FarmerPlainCondition =
        "(\"PhoneNumber\" IS NOT NULL AND \"PhoneNumber\" <> '' AND \"PhoneNumber\" NOT LIKE 'enc:v1:%') OR " +
        "(\"Address\" IS NOT NULL AND \"Address\" <> '' AND \"Address\" NOT LIKE 'enc:v1:%') OR " +
        "(\"PhoneNumber\" IS NOT NULL AND \"PhoneNumber\" <> '' AND \"PhoneHash\" IS NULL) OR " +
        "(\"Latitude\" IS NOT NULL AND CAST(\"Latitude\" AS TEXT) NOT LIKE 'enc:v1:%') OR " +
        "(\"Longitude\" IS NOT NULL AND CAST(\"Longitude\" AS TEXT) NOT LIKE 'enc:v1:%')";

    private const string CustomerPlainCondition =
        "(\"PhoneNumber\" IS NOT NULL AND \"PhoneNumber\" <> '' AND \"PhoneNumber\" NOT LIKE 'enc:v1:%') OR " +
        "(\"Address\" IS NOT NULL AND \"Address\" <> '' AND \"Address\" NOT LIKE 'enc:v1:%') OR " +
        "(\"PhoneNumber\" IS NOT NULL AND \"PhoneNumber\" <> '' AND \"PhoneHash\" IS NULL)";

    private const string GardenPlainCondition =
        "(\"Latitude\" IS NOT NULL AND CAST(\"Latitude\" AS TEXT) NOT LIKE 'enc:v1:%') OR " +
        "(\"Longitude\" IS NOT NULL AND CAST(\"Longitude\" AS TEXT) NOT LIKE 'enc:v1:%') OR " +
        "(\"BoundaryGeoJson\" IS NOT NULL AND \"BoundaryGeoJson\" <> '' AND \"BoundaryGeoJson\" NOT LIKE 'enc:v1:%')";

    /// <summary>
    /// Chọn Id các dòng còn dạng rõ. SQL thô nên không bị bộ lọc tenant/soft-delete và không đi qua converter.
    /// <paramref name="plainCondition"/> chỉ nhận hằng số ở trên, không bao giờ nhận input.
    /// </summary>
    private static async Task<List<Guid>> SelectIdsAsync(
        ArilyDbContext db, string table, Guid? afterId, int batchSize, string plainCondition)
    {
        // Tên bảng và điều kiện lấy từ hằng số, không từ input. Giá trị truyền bằng tham số.
        var sql =
            $"SELECT \"Id\" AS \"Value\" FROM \"{table}\" " +
            "WHERE \"Id\" > {0} AND (" + plainCondition + ") " +
            "ORDER BY \"Id\" " +
            "LIMIT {1}";

        return await db.Database
            .SqlQueryRaw<Guid>(sql, afterId ?? Guid.Empty, batchSize)
            .ToListAsync();
    }
}
