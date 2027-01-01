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
using Microsoft.Extensions.Logging;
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
using Serilog;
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

        // Elasticsearch / Elastic APM: mặc định TẮT, bật bằng App:Elasticsearch:Enabled / App:ElasticApm:Enabled
        if (configuration.GetValue<bool>("App:Elasticsearch:Enabled"))
        {
            context.Services.AddHostedService<ElasticsearchSetupService>();
        }

        if (configuration.GetValue<bool>("App:ElasticApm:Enabled"))
        {
            context.Services.AddAllElasticApm();
        }

        WarnMissingProductionSettings(configuration);
    }

    // Ngoài Development: cảnh báo rõ khi thiếu cấu hình bắt buộc qua biến môi trường.
    private static void WarnMissingProductionSettings(IConfiguration configuration)
    {
        var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production";
        if (string.Equals(env, "Development", StringComparison.OrdinalIgnoreCase)) return;

        var required = new[]
        {
            "App:SelfUrl", "App:CorsOrigins", "AuthServer:Authority",
            "ConnectionStrings:Default", "Redis:Configuration", "StringEncryption:DefaultPassPhrase"
        };
        foreach (var key in required)
        {
            if (string.IsNullOrWhiteSpace(configuration[key]))
            {
                Log.Warning("Thiếu cấu hình {Key} (biến môi trường {EnvVar}). Cần đặt trước khi chạy ngoài Development.",
                    key, key.Replace(":", "__"));
            }
        }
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

        // URL /f/{token} chứa secret: không ghi audit log (IgnoredUrls nằm ở AspNetCoreAuditingOptions, không phải AbpAuditingOptions).
        Configure<Volo.Abp.AspNetCore.Auditing.AbpAspNetCoreAuditingOptions>(options =>
        {
            options.IgnoredUrls.Add("/f/");
            options.IgnoredUrls.Add("/t/");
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
        // Trang truy xuất /t/{token}: người mua quét QR ở chợ/siêu thị dùng chung mạng nên hạn mức theo IP cao hơn /f/ (mặc định 300).
        var tracePermitLimit = int.TryParse(configuration["App:LotTrace:RateLimitPerMinute"], out var traceConfigured) && traceConfigured > 0
            ? traceConfigured
            : 300;
        var signupPermitLimit = Arily.Controllers.Plans.SignupRateLimit.GetPermitLimit(configuration);
        // Giới hạn POST theo từng link: mặc định 30 lần / 10 phút (App:FarmerPortal:PostLimitPerLink, PostWindowMinutes).
        var postPermitLimit = int.TryParse(configuration["App:FarmerPortal:PostLimitPerLink"], out var postConfigured) && postConfigured > 0
            ? postConfigured
            : 30;
        var postWindowMinutes = int.TryParse(configuration["App:FarmerPortal:PostWindowMinutes"], out var windowConfigured) && windowConfigured > 0
            ? windowConfigured
            : 10;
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
            // Trang truy xuất công khai /t/{token}: policy riêng, hạn mức theo IP cấu hình bằng App:LotTrace:RateLimitPerMinute.
            options.AddPolicy(Arily.Controllers.Inventory.LotTracePublicController.PolicyName, httpContext =>
                System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                    {
                        PermitLimit = tracePermitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            // Đăng ký tenant công khai (W-15): hạn mức theo IP, cấu hình bằng App:Signup:RateLimitPerMinute (mặc định 5).
            options.AddPolicy(Arily.Controllers.Plans.SignupController.PolicyName, httpContext =>
                Arily.Controllers.Plans.SignupRateLimit.CreatePartition(httpContext, signupPermitLimit));
            // Giới hạn thứ hai: POST dưới /f/{token} theo từng link (khoá = SHA-256 của token), chống lạm dụng từ nhiều IP.
            // Dùng GlobalLimiter để chạy cùng policy theo IP của controller (policy ở action sẽ ghi đè policy ở class).
            options.GlobalLimiter = System.Threading.RateLimiting.PartitionedRateLimiter.Create<Microsoft.AspNetCore.Http.HttpContext, string>(httpContext =>
            {
                if (!Microsoft.AspNetCore.Http.HttpMethods.IsPost(httpContext.Request.Method)
                    || !httpContext.Request.Path.StartsWithSegments("/f", out var rest)
                    || !rest.HasValue)
                    return System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("none");
                // /f/{token}/...: lấy segment đầu sau /f/, băm SHA-256 để key không chứa token.
                var token = rest.Value!.Trim('/').Split('/')[0];
                var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
                return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                    key,
                    _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                    {
                        PermitLimit = postPermitLimit,
                        Window = TimeSpan.FromMinutes(postWindowMinutes),
                        QueueLimit = 0
                    });
            });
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
            var fwdConfig = context.ServiceProvider.GetRequiredService<IConfiguration>().GetSection("App:ForwardedHeaders");
            var proxies = fwdConfig.GetSection("KnownProxies").Get<string[]>() ?? Array.Empty<string>();
            var networks = fwdConfig.GetSection("KnownNetworks").Get<string[]>() ?? Array.Empty<string>();
            var logger = context.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ArilyHttpApiHostModule>>();

            forwardedOptions.KnownNetworks.Clear();
            forwardedOptions.KnownProxies.Clear();
            if (proxies.Length == 0 && networks.Length == 0)
            {
                // Giữ hành vi cũ (tin mọi proxy) nhưng cảnh báo: client ngoài có thể giả X-Forwarded-For để né rate limit.
                logger.LogWarning("App:ForwardedHeaders:Enabled=true nhưng KnownProxies/KnownNetworks trống; đang tin mọi nguồn X-Forwarded-For. Nên khai báo proxy/ingress.");
            }
            else
            {
                foreach (var p in proxies)
                {
                    if (System.Net.IPAddress.TryParse(p, out var address))
                        forwardedOptions.KnownProxies.Add(address);
                    else
                        logger.LogWarning("App:ForwardedHeaders:KnownProxies có giá trị không hợp lệ, bỏ qua.");
                }
                foreach (var n in networks)
                {
                    var parts = n.Split('/');
                    if (parts.Length == 2 && System.Net.IPAddress.TryParse(parts[0], out var prefix) && int.TryParse(parts[1], out var len))
                        forwardedOptions.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(prefix, len));
                    else
                        logger.LogWarning("App:ForwardedHeaders:KnownNetworks có giá trị không đúng dạng CIDR, bỏ qua.");
                }
            }
            app.UseForwardedHeaders(forwardedOptions);
        }

        // Header bảo mật cho mọi response dưới /f/ (cả 400 do bind lỗi và 429), đặt trước rate limiter.
        app.Use(async (httpContext, next) =>
        {
            if (Arily.Controllers.FarmerLinks.FarmerPortalSecurityHeaders.AppliesTo(httpContext.Request.Path))
                Arily.Controllers.FarmerLinks.FarmerPortalSecurityHeaders.Apply(httpContext.Response.Headers);
            if (Arily.Controllers.Inventory.LotTraceSecurityHeaders.AppliesTo(httpContext.Request.Path))
                Arily.Controllers.Inventory.LotTraceSecurityHeaders.Apply(httpContext.Response.Headers);
            await next();
        });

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
