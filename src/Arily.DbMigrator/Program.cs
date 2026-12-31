using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;

namespace Arily.DbMigrator;

class Program
{
    static async Task Main(string[] args)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Volo.Abp", LogEventLevel.Warning)
#if DEBUG
                .MinimumLevel.Override("Arily", LogEventLevel.Debug)
#else
                .MinimumLevel.Override("Arily", LogEventLevel.Information)
#endif
                .Enrich.FromLogContext()
            .WriteTo.Async(c => c.File("Logs/logs.txt"))
            .WriteTo.Async(c => c.Console())
            .CreateLogger();

        var command = DbMigratorCommand.Parse(args);
        await CreateHostBuilder(args, command).RunConsoleAsync();
    }

    public static IHostBuilder CreateHostBuilder(string[] args) => CreateHostBuilder(args, DbMigratorCommand.Parse(args));

    private static IHostBuilder CreateHostBuilder(string[] args, DbMigratorCommand command) =>
        // Cờ riêng của DbMigrator (vd --reencrypt-pii) bị bỏ khỏi IConfiguration: provider dòng lệnh không hiểu cờ không có giá trị.
        // Các tham số cấu hình khác (vd --ConnectionStrings:Default=...) vẫn giữ nguyên.
        Host.CreateDefaultBuilder(DbMigratorCommand.StripOwnArgs(args))
            .UseContentRoot(AppContext.BaseDirectory)
            .AddAppSettingsSecretsJson()
            .ConfigureLogging((context, logging) => logging.ClearProviders())
            .ConfigureServices((hostContext, services) =>
            {
                services.AddSingleton(command);
                services.AddHostedService<DbMigratorHostedService>();
            });
}
