using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Arily.Data;
using Arily.Privacy;
using Serilog;
using Volo.Abp;
using Volo.Abp.Data;

namespace Arily.DbMigrator;

public class DbMigratorHostedService : IHostedService
{
    private readonly IHostApplicationLifetime _hostApplicationLifetime;
    private readonly IConfiguration _configuration;
    private readonly DbMigratorCommand _command;

    public DbMigratorHostedService(
        IHostApplicationLifetime hostApplicationLifetime,
        IConfiguration configuration,
        DbMigratorCommand command)
    {
        _hostApplicationLifetime = hostApplicationLifetime;
        _configuration = configuration;
        _command = command;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using (var application = await AbpApplicationFactory.CreateAsync<ArilyDbMigratorModule>(options =>
        {
           options.Services.ReplaceConfiguration(_configuration);
           options.UseAutofac();
           options.Services.AddLogging(c => c.AddSerilog());
           options.AddDataMigrationEnvironment();
        }))
        {
            await application.InitializeAsync();

            if (_command.ReEncryptPii)
            {
                // Chỉ mã hoá lại PII; không migrate/seed. Log chỉ có số lượng (xem docs/ops/pii-keys.md).
                await application
                    .ServiceProvider
                    .GetRequiredService<PiiReEncryptionService>()
                    .RunAsync(_command.DryRun, _command.BatchSize, cancellationToken);
            }
            else
            {
                await application
                    .ServiceProvider
                    .GetRequiredService<ArilyDbMigrationService>()
                    .MigrateAsync();
            }

            await application.ShutdownAsync();

            _hostApplicationLifetime.StopApplication();
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
