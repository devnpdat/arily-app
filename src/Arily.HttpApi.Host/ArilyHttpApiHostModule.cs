using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Arily.EntityFrameworkCore;
using Arily.MultiTenancy;
using Microsoft.OpenApi.Models;
using OpenIddict.Validation.AspNetCore;
using Volo.Abp;
using Volo.Abp.Account.Web;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Basic;
using Volo.Abp.AspNetCore.Serilog;
using Arily.Auditing;
using Arily.Elasticsearch;
using Arily.Interceptor;
using Elastic.Apm.NetCoreAll;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Auditing;
using Volo.Abp.Autofac;
using Medallion.Threading;
using Medallion.Threading.Redis;
using StackExchange.Redis;
using Volo.Abp.Caching.StackExchangeRedis;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Swashbuckle;

namespace Arily;

[DependsOn(
    typeof(ArilyHttpApiModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreMultiTenancyModule),
    typeof(ArilyApplicationModule),
    typeof(ArilyEntityFrameworkCoreModule),
    typeof(AbpAccountWebOpenIddictModule),
    typeof(AbpAspNetCoreMvcUiBasicThemeModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpSwashbuckleModule),
    typeof(AbpCachingStackExchangeRedisModule),
    typeof(AbpDistributedLockingModule)
)]
public class ArilyHttpApiHostModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<OpenIddictBuilder>(builder =>
        {
            builder.AddValidation(options =>
            {
                options.AddAudiences("Arily");
                options.UseLocalServer();
                options.UseAspNetCore();
            });
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        ConfigureAuthentication(context);
        ConfigureAuditLogging(context, configuration);
        ConfigureRedis(context, configuration);
        ConfigureCors(context, configuration);
        ConfigureRateLimiting(context, configuration);
        ConfigureSwaggerServices(context, configuration);

        context.Services.AddHttpClient();
        context.Services.AddHostedService<ElasticsearchSetupService>();
        context.Services.AddAllElasticApm();
    }

    private static void ConfigureRedis(ServiceConfigurationContext context, IConfiguration configuration)
    {
        var redisConfig = configuration["Redis:Configuration"];
        if (redisConfig.IsNullOrEmpty()) return;

        // IDistributedCache — dùng bởi ABP internals (session, permission cache...)
        context.Services.AddStackExchangeRedisCache(options =>
            options.Configuration = redisConfig);

        // IConnectionMultiplexer — dùng bởi RedisService (String + Hash operations)
        var connection = ConnectionMultiplexer.Connect(redisConfig!);
        context.Services.AddSingleton<IConnectionMultiplexer>(connection);

        // Khoá phân tán (Medallion) cho FarmerDebtLedgerManager; không có Redis thì ABP dùng local lock mặc định
        context.Services.AddSingleton<IDistributedLockProvider>(_ =>
            new RedisDistributedSynchronizationProvider(connection.GetDatabase()));
    }

    private void ConfigureAuditLogging(ServiceConfigurationContext context, IConfiguration configuration)
    {
        Configure<AbpAuditingOptions>(options =>
        {
            options.IsEnabled = bool.Parse(configuration["AbpAuditingOptions:IsEnabled"]!);
            options.HideErrors = bool.Parse(configuration["AbpAuditingOptions:HideErrors"]!);
            options.IsEnabledForAnonymousUsers = bool.Parse(configuration["AbpAuditingOptions:IsEnabledForAnonymousUsers"]!);
            options.AlwaysLogOnException = bool.Parse(configuration["AbpAuditingOptions:AlwaysLogOnException"]!);
            options.IsEnabledForGetRequests = bool.Parse(configuration["AbpAuditingOptions:IsEnabledForGetRequests"]!);
            options.ApplicationName = configuration["AbpAuditingOptions:ApplicationName"];
            options.EntityHistorySelectors.AddAllEntities();
        });

        Configure<CustomAuditLogOptions>(options =>
        {
            options.IsEnabledLogResponse = bool.Parse(configuration["AbpAuditingOptions:IsEnabledLogResponse"]!);
        });

        context.Services.Replace(
            ServiceDescriptor.Transient<AuditingInterceptor, CustomAuditingInterceptor>()
        );
    }

    private void ConfigureAuthentication(ServiceConfigurationContext context)
    {
        context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;
        });
    }

    private static void ConfigureSwaggerServices(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddAbpSwaggerGenWithOAuth(
            configuration["AuthServer:Authority"]!,
            new Dictionary<string, string>
            {
                { "Arily", "Arily API" }
            },
            options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "Arily API", Version = "v1" });
                options.DocInclusionPredicate((docName, description) => true);
                options.CustomSchemaIds(type => type.FullName);
            });
    }

    /// <summary>Giới hạn req/phút theo IP (mặc định 120, cấu hình App:FarmerPortal:RateLimitPerMinute) cho trang ẩn danh /f/{token}; quá hạn mức trả 429.</summary>
    private static void ConfigureRateLimiting(ServiceConfigurationContext context, IConfiguration configuration)
    {
        // Mạng di động VN dùng CGNAT nên nhiều nông dân chung 1 IP; token 256 bit không dò được nên hạn mức khá rộng.
        var permitLimit = int.TryParse(configuration["App:FarmerPortal:RateLimitPerMinute"], out var configured) && configured > 0
            ? configured
            : 120;
        context.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Arily.Controllers.FarmerLinks.FarmerPortalController.PolicyName, httpContext =>
                System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            options.OnRejected = (ctx, _) =>
            {
                ctx.HttpContext.Response.Headers["Retry-After"] = "60";
                ctx.HttpContext.Response.Headers["Cache-Control"] = "no-store";
                return ValueTask.CompletedTask;
            };
        });
    }

    private void ConfigureCors(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(builder =>
            {
                builder
                    .WithOrigins(configuration["App:CorsOrigins"]?
                        .Split(",", StringSplitOptions.RemoveEmptyEntries)
                        .Select(o => o.RemovePostFix("/"))
                        .ToArray() ?? Array.Empty<string>())
                    .WithExposedHeaders("Grpc-Status", "Grpc-Message", "Grpc-Encoding", "Grpc-Accept-Encoding", "X-Abp-Remote-Service-Error-Code", "X-Abp-Remote-Service-Error-Message", "X-Abp-Error-Code", "X-Abp-Error-Details")
                    .SetIsOriginAllowedToAllowWildcardSubdomains()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();
        app.UseCorrelationId();

        // Chỉ bật khi chạy sau reverse proxy/ingress để lấy đúng IP client (rate limit, IpHash).
        if (context.ServiceProvider.GetRequiredService<IConfiguration>().GetValue<bool>("App:ForwardedHeaders:Enabled"))
        {
            var forwardedOptions = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
            {
                ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                                   | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto,
                ForwardLimit = 1
            };
            forwardedOptions.KnownNetworks.Clear();
            forwardedOptions.KnownProxies.Clear();
            app.UseForwardedHeaders(forwardedOptions);
        }

        app.UseRouting();
        app.UseRateLimiter();
        app.UseCors();
        app.UseAuthentication();
        app.UseAbpOpenIddictValidation();

        if (MultiTenancyConsts.IsEnabled)
        {
            app.UseMultiTenancy();
        }

        app.UseUnitOfWork();
        app.UseDynamicClaims();
        app.UseAuthorization();

        app.UseSwagger();
        app.UseAbpSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "Arily API");

            var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();
            c.OAuthClientId(configuration["AuthServer:SwaggerClientId"]);
            c.OAuthScopes("Arily");
        });

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints();
    }
}
