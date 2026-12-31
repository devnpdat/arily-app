using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Arily.Privacy;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;

namespace Arily.EntityFrameworkCore;

[DependsOn(
    typeof(ArilyApplicationTestModule),
    typeof(ArilyEntityFrameworkCoreModule),
    typeof(AbpEntityFrameworkCoreSqliteModule)
    )]
public class ArilyEntityFrameworkCoreTestModule : AbpModule
{
    private SqliteConnection? _sqliteConnection;

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<FeatureManagementOptions>(options =>
        {
            options.SaveStaticFeaturesToDatabase = false;
            options.IsDynamicFeatureStoreEnabled = false;
        });
        Configure<PermissionManagementOptions>(options =>
        {
            options.SaveStaticPermissionsToDatabase = false;
            options.IsDynamicPermissionStoreEnabled = false;
        });
        Configure<SettingManagementOptions>(options =>
        {
            options.SaveStaticSettingsToDatabase = false;
            options.IsDynamicSettingStoreEnabled = false;
        });
        context.Services.AddAlwaysDisableUnitOfWorkTransaction();

        // Giống AlwaysAllow, nhưng cho phép test bật cờ từ chối quyền Arily.Pii.ViewFullPhone.
        context.Services.Replace(ServiceDescriptor.Singleton<IAuthorizationService, DenyPermissionAuthorizationService>());

        // Tenant trong test là Guid ngẫu nhiên, không có trong DB: dùng store giả mặc định "active".
        context.Services.Replace(ServiceDescriptor.Singleton<Volo.Abp.MultiTenancy.ITenantStore, FakeTenantStore>());
        context.Services.AddSingleton(sp => (FakeTenantStore)sp.GetRequiredService<Volo.Abp.MultiTenancy.ITenantStore>());

        // Ring như sau khi xoay khoá: khoá hiện tại (tạm, k1) + một khoá đã nghỉ của test (PiiReEncryptionTests).
        context.Services.Replace(ServiceDescriptor.Singleton(sp => PiiKeyRingFactory.Create(
            sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
            sp.GetRequiredService<IAbpHostEnvironment>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PiiProtector>>(),
            name => name == PiiKeyRingFactory.RetiredKeysVar
                ? PiiTestKeys.RetiredKeysValue
                : System.Environment.GetEnvironmentVariable(name))));

        ConfigureInMemorySqlite(context.Services);
    }

    private void ConfigureInMemorySqlite(IServiceCollection services)
    {
        _sqliteConnection = CreateDatabaseAndGetConnection();

        services.Configure<AbpDbContextOptions>(options =>
        {
            options.Configure(context =>
            {
                context.DbContextOptions.UseSqlite(_sqliteConnection);
            });
        });
    }

    public override void OnApplicationShutdown(ApplicationShutdownContext context)
    {
        _sqliteConnection?.Dispose();
    }

    private static SqliteConnection CreateDatabaseAndGetConnection()
    {
        var connection = new AbpUnitTestSqliteConnection("Data Source=:memory:");
        connection.Open();

        var options = new DbContextOptionsBuilder<ArilyDbContext>()
            .UseSqlite(connection)
            .Options;

        using (var context = new ArilyDbContext(options))
        {
            context.GetService<IRelationalDatabaseCreator>().CreateTables();
        }

        return connection;
    }
}
