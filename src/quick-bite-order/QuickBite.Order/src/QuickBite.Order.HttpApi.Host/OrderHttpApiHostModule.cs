using Confluent.Kafka;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using QuickBite.Order.Domain;
using QuickBite.Order.EntityFrameworkCore;
using QuickBite.Order.HealthCheck;
using QuickBite.Order.Infrastructure;
using QuickBite.Order.Middleware;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Authentication.JwtBearer;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.Libs;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.Autofac;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.EventBus.Kafka;
using Volo.Abp.Kafka;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Swashbuckle;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.VirtualFileSystem;

namespace QuickBite.Order;

[DependsOn(
    typeof(OrderHttpApiModule),
    typeof(AbpAutofacModule),
    typeof(OrderApplicationModule),
    typeof(OrderEntityFrameworkCoreModule),
    typeof(OrderInfrastructureModule),
    typeof(AbpAspNetCoreAuthenticationJwtBearerModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpSwashbuckleModule),
    typeof(AbpEventBusKafkaModule)
)]
public class OrderHttpApiHostModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        //PreConfigure<OpenIddictBuilder>(builder =>
        //{
        //    builder.AddValidation(options =>
        //    {
        //        options.AddAudiences("Order");
        //        options.UseLocalServer();
        //        options.UseAspNetCore();
        //    });
        //});
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        ConfigureKafka(configuration);
        ConfigureAuthentication(context, configuration);
        context.Services.AddHttpClient();
        context.Services.AddMemoryCache();
        context.Services.AddHttpContextAccessor();
        ConfigureBundles();
        ConfigureUrls(configuration);
        ConfigureConventionalControllers();
        ConfigureVirtualFileSystem(context);
        ConfigureCors(context, configuration);
        ConfigureSwaggerServices(context, configuration);
        ConfigureHealthChecks(context);

        Configure<AbpBackgroundJobOptions>(options =>
        {
            options.IsJobExecutionEnabled = true;
        });
    }


    private void ConfigureKafka(IConfiguration configuration)
    {
        var bootstrapServers = configuration["Kafka:Connections:Default"] ?? configuration["Kafka:Producer:BootstrapServers"];
        var producerSection = configuration.GetSection("Kafka:Producer");

        Configure<AbpKafkaOptions>(options =>
        {
            if (!string.IsNullOrEmpty(bootstrapServers))
            {
                var clientConfig = new ClientConfig
                {
                    BootstrapServers = bootstrapServers,
                    ReconnectBackoffMs = 1000,
                    ReconnectBackoffMaxMs = 10000,
                    SocketKeepaliveEnable = true
                };
                if (Enum.TryParse<SecurityProtocol>(producerSection["SecurityProtocol"], out var sp)) clientConfig.SecurityProtocol = sp;
                if (Enum.TryParse<SaslMechanism>(producerSection["SaslMechanism"], out var sm)) clientConfig.SaslMechanism = sm;
                clientConfig.SaslUsername = producerSection["SaslUsername"];
                clientConfig.SaslPassword = producerSection["SaslPassword"];
                if (bool.TryParse(producerSection["EnableSslCertificateVerification"], out var verify)) clientConfig.EnableSslCertificateVerification = verify;

                options.Connections["Default"] = clientConfig;
                options.Connections["KafkaEventBus"] = clientConfig;
            }

            options.ConfigureConsumer = config =>
            {
                configuration.GetSection("Kafka:Consumer").Bind(config);
                config.ClientId = "order-service-abp-consumer";
                if (!string.IsNullOrEmpty(bootstrapServers)) config.BootstrapServers = bootstrapServers;
            };

            options.ConfigureProducer = config =>
            {
                configuration.GetSection("Kafka:Producer").Bind(config);
                config.ClientId = "order-service-abp-producer";
                if (!string.IsNullOrEmpty(bootstrapServers)) config.BootstrapServers = bootstrapServers;
            };

            options.ConfigureTopic = specification =>
            {
                specification.NumPartitions = 3;
                specification.ReplicationFactor = 3;
            };
        });

        Configure<AbpKafkaEventBusOptions>(options =>
        {
            options.TopicName = configuration["Kafka:EventBus:TopicName"] ?? "order-events";
            options.GroupId = configuration["Kafka:EventBus:GroupId"] ?? "order-service-group";
            options.ConnectionName = "KafkaEventBus";
        });

    }

    private void ConfigureAuthentication(ServiceConfigurationContext context, IConfiguration configuration)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        var authorityRaw = configuration["AuthServer:Authority"]
            ?? configuration["Identity:Url"]
            ?? Environment.GetEnvironmentVariable("IDENTITY_URL");

        if (string.IsNullOrWhiteSpace(authorityRaw))
        {
            throw new InvalidOperationException(
                "Identity Authority URL must be configured via AuthServer:Authority, Identity:Url, or IDENTITY_URL.");
        }

        var authority = authorityRaw.TrimEnd('/') + "/";
        var metadataAddress = configuration["AuthServer:MetadataAddress"];
        var validIssuersRaw = configuration["AuthServer:ValidIssuers"]
            ?? Environment.GetEnvironmentVariable("JWT_ISSUER");
        var validIssuers = string.IsNullOrWhiteSpace(validIssuersRaw)
            ? new[] { authority, authority.TrimEnd('/') }
            : validIssuersRaw
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(u => u.TrimEnd('/'))
                .SelectMany(u => new[] { u, u + "/" })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        var allowedClientIds = (configuration["AuthServer:AllowedClientIds"]
            ?? Environment.GetEnvironmentVariable("ALLOWED_CLIENT_IDS")
            ?? "QuickBite_Portal,quickbite_web,quickbite_swagger")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        context.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddAbpJwtBearer(options =>
            {
                options.Authority = authority;
                if (!string.IsNullOrWhiteSpace(metadataAddress))
                {
                    options.MetadataAddress = metadataAddress;
                }
                options.RequireHttpsMetadata =
                    configuration.GetValue<bool?>("AuthServer:RequireHttpsMetadata")
                    ?? !hostingEnvironment.IsDevelopment();
                options.SaveToken = true;

                if (hostingEnvironment.IsDevelopment())
                {
                    // Allow self-signed HTTPS certificates for local Identity Server backchannel JWKS fetch
                    options.BackchannelHttpHandler = new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback =
                            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                    };
                }

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    ValidateIssuer = true,
                    ValidIssuers = validIssuers,
                    ValidateAudience = false, // Isolated via AllowedClientIds check in OnTokenValidated
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ctx =>
                    {
                        var clientId = ctx.Principal?.FindFirst("azp")?.Value
                            ?? ctx.Principal?.FindFirst("client_id")?.Value;

                        if (string.IsNullOrWhiteSpace(clientId) || !allowedClientIds.Contains(clientId))
                        {
                            ctx.Fail("Token client_id is not allowed for Order Service.");
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;
        });
    }

    private void ConfigureBundles()
    {
        //Configure<AbpBundlingOptions>(options =>
        //{
        //    options.StyleBundles.Configure(
        //        LeptonXLiteThemeBundles.Styles.Global,
        //        bundle =>
        //        {
        //            bundle.AddFiles("/global-styles.css");
        //        }
        //    );
        //});
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
            options.RedirectAllowedUrls.AddRange(configuration["App:RedirectAllowedUrls"]?.Split(',') ?? Array.Empty<string>());

            options.Applications["Angular"].RootUrl = configuration["App:ClientUrl"];
        });


        Configure<AbpMvcLibsOptions>(options =>
        {
            options.CheckLibs = false;
        });

    }

    private void ConfigureVirtualFileSystem(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        if (hostingEnvironment.IsDevelopment())
        {
            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.ReplaceEmbeddedByPhysical<OrderDomainSharedModule>(
                    Path.Combine(hostingEnvironment.ContentRootPath,
                        $"..{Path.DirectorySeparatorChar}QuickBite.Order.Domain.Shared"));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderDomainModule>(
                    Path.Combine(hostingEnvironment.ContentRootPath,
                        $"..{Path.DirectorySeparatorChar}QuickBite.Order.Domain"));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderApplicationContractsModule>(
                    Path.Combine(hostingEnvironment.ContentRootPath,
                        $"..{Path.DirectorySeparatorChar}QuickBite.Order.Application.Contracts"));
                options.FileSets.ReplaceEmbeddedByPhysical<OrderApplicationModule>(
                    Path.Combine(hostingEnvironment.ContentRootPath,
                        $"..{Path.DirectorySeparatorChar}QuickBite.Order.Application"));
            });
        }
    }

    private void ConfigureConventionalControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(OrderApplicationModule).Assembly);
        });
    }

    private static void ConfigureSwaggerServices(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddAbpSwaggerGenWithOAuth(
            configuration["AuthServer:Authority"]!,
            new Dictionary<string, string>
            {
                    {"Order", "Order API"}
            },
            options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "Order API", Version = "v1" });
                options.DocInclusionPredicate((docName, description) => true);
                options.CustomSchemaIds(type => type.FullName);
            });
    }

    private void ConfigureCors(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(builder =>
            {
                var origins = configuration["App:CorsOrigins"]?
                    .Split(",", StringSplitOptions.RemoveEmptyEntries)
                    .Select(o => o.RemovePostFix("/"))
                    .ToArray() ?? Array.Empty<string>();

                if (origins.Length > 0)
                {
                    builder.WithOrigins(origins)
                           .SetIsOriginAllowedToAllowWildcardSubdomains();
                }
                else
                {
                    builder.SetIsOriginAllowed(_ => true);
                }

                builder
                    .WithAbpExposedHeaders()
                    .WithExposedHeaders("Content-Disposition", "X-Document-Code", "X-Document-Id")
                    .SetIsOriginAllowed(_ => true)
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

        // 1. CORS MUST BE FIRST SO ALL PROBES AND HEALTH CHECKS HAVE ACCESS-CONTROL-ALLOW-ORIGIN
        app.UseCors();

        // 2. Fast root probe response for Render port scanner, health checks, and wake-up pings
        app.Use(async (httpContext, next) =>
        {
            var origin = httpContext.Request.Headers.Origin.ToString();
            if (!string.IsNullOrEmpty(origin))
            {
                httpContext.Response.Headers.AccessControlAllowOrigin = origin;
                httpContext.Response.Headers.AccessControlAllowCredentials = "true";
                httpContext.Response.Headers.AccessControlAllowHeaders = "*";
                httpContext.Response.Headers.AccessControlAllowMethods = "GET, POST, OPTIONS, HEAD";
                httpContext.Response.Headers.AccessControlExposeHeaders = "Content-Disposition, X-Document-Code, X-Document-Id";
            }

            if (HttpMethods.IsOptions(httpContext.Request.Method))
            {
                httpContext.Response.StatusCode = StatusCodes.Status204NoContent;
                return;
            }

            // A. Respond instantly to HEAD requests (Render port scanning & liveness probes)
            if (HttpMethods.IsHead(httpContext.Request.Method))
            {
                httpContext.Response.StatusCode = StatusCodes.Status200OK;
                return;
            }

            // B. Fast probe response for /healthz (liveness probe)
            if (httpContext.Request.Path == "/healthz")
            {
                httpContext.Response.StatusCode = StatusCodes.Status200OK;
                httpContext.Response.ContentType = "application/json";
                await httpContext.Response.WriteAsync("{\"status\":\"Healthy\",\"service\":\"order-service\"}");
                return;
            }

            // C. Route rewrite: when calling API with /api/... (e.g. /api/order/...), route to /api/app/... for ABP Conventional Controllers
            if (httpContext.Request.Path.StartsWithSegments("/api", out var remaining) &&
                !httpContext.Request.Path.StartsWithSegments("/api/app") &&
                !httpContext.Request.Path.StartsWithSegments("/api/health"))
            {
                httpContext.Request.Path = "/api/app" + remaining;
            }

            await next();
        });

        // 3. Health check endpoints (Primary health check is mapped to root "/")
        app.UseHealthChecks("/", new HealthCheckOptions
        {
            ResponseWriter = WriteHealthResponse
        });
        app.UseHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = WriteHealthResponse
        });
        app.UseHealthChecks("/api/health", new HealthCheckOptions
        {
            ResponseWriter = WriteHealthResponse
        });
        app.UseHealthChecks("/api/app/health", new HealthCheckOptions
        {
            ResponseWriter = WriteHealthResponse
        });
        app.UseHealthChecks("/api/app/v1/health", new HealthCheckOptions
        {
            ResponseWriter = WriteHealthResponse
        });

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();

        if (!env.IsDevelopment())
        {
            //app.UseErrorPage();
        }

        app.UseCorrelationId();

        app.UseMiddleware<DatabaseUnavailableMiddleware>();
        app.UseMiddleware<ResponseWrapperMiddleware>();
        app.MapAbpStaticAssets();
        app.UseRouting();
        app.UseCors();
        app.UseAuthentication();
        app.UseUnitOfWork();
        app.UseDynamicClaims();
        app.UseAuthorization();

        app.UseSwagger();
        app.UseAbpSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "Order API");

            var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();
            c.OAuthClientId(configuration["AuthServer:SwaggerClientId"]);
            c.OAuthScopes("Order");
        });

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints();
    }

    private void ConfigureHealthChecks(ServiceConfigurationContext context)
    {
        context.Services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database")
            .AddCheck<KafkaHealthCheck>("kafka")
            .AddCheck<SystemResourceHealthCheck>("system_resources")
            .AddCheck<BackgroundJobHealthCheck>("background_jobs");
    }

    private static async Task WriteHealthResponse(HttpContext context, HealthReport report)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (!string.IsNullOrEmpty(origin))
        {
            context.Response.Headers.AccessControlAllowOrigin = origin;
            context.Response.Headers.AccessControlAllowCredentials = "true";
            context.Response.Headers.AccessControlAllowHeaders = "*";
            context.Response.Headers.AccessControlAllowMethods = "GET, POST, OPTIONS, HEAD";
        }
        context.Response.ContentType = "application/json";
        var response = new
        {
            status = report.Status.ToString(),
            total_duration_ms = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            timestamp = DateTime.UtcNow,
            entries = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString(),
                    description = entry.Value.Description,
                    data = entry.Value.Data.Count > 0 ? entry.Value.Data : null,
                    duration_ms = Math.Round(entry.Value.Duration.TotalMilliseconds, 2),
                    exception = entry.Value.Exception?.Message
                })
        };

        context.Response.StatusCode = report.Status == HealthStatus.Unhealthy
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status200OK;

        await context.Response.WriteAsJsonAsync(response);
    }
}
