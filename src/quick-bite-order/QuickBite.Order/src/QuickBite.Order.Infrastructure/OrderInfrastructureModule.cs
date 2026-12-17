using System;
using System.Threading.Tasks;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuickBite.Order.Domain;
using QuickBite.Order.Domain.Orders.Billing;
using QuickBite.Order.Infrastructure.BackgroundWorkers;
using QuickBite.Order.Infrastructure.Billing;
using QuickBite.Order.Infrastructure.MassTransit.Consumers;
using QuickBite.Order.Infrastructure.MassTransit.StateMachine;
using QuickBite.Order.Domain.Shared.Event;
using Volo.Abp;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Modularity;

namespace QuickBite.Order.Infrastructure;

[DependsOn(
    typeof(OrderDomainModule),
    typeof(AbpBackgroundWorkersModule)
)]
public class OrderInfrastructureModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        context.Services.Configure<RefundReconciliationOptions>(
            configuration.GetSection(RefundReconciliationOptions.SectionName));

        context.Services.Configure<QuickSignOptions>(
            configuration.GetSection(QuickSignOptions.SectionName));

        context.Services.AddTransient<IOrderBillPdfGenerator, QuestPdfOrderBillGenerator>();

        context.Services.AddHttpClient<IQuickSignClient, QuickSignHttpClient>((sp, client) =>
        {
            var quickSignSection = configuration.GetSection(QuickSignOptions.SectionName);
            var baseUrl = quickSignSection[nameof(QuickSignOptions.BaseUrl)] ?? "http://localhost:5001";
            if (!baseUrl.EndsWith('/'))
            {
                baseUrl += "/";
            }

            client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);

            if (int.TryParse(quickSignSection[nameof(QuickSignOptions.TimeoutSeconds)], out var timeoutSeconds) && timeoutSeconds > 0)
            {
                client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
            }
            else
            {
                client.Timeout = TimeSpan.FromSeconds(30);
            }
        });

        context.Services.AddMassTransit(x =>
        {
            x.AddSagaStateMachine<OrderStateMachine, OrderSagaStateInstance>()
             .InMemoryRepository();

            x.UsingInMemory((ctx, cfg) =>
            {
                cfg.ConfigureEndpoints(ctx);
            });

            x.AddRider(rider =>
            {
                rider.AddConsumer<CatalogEventConsumer>();
                rider.AddConsumer<FulfillmentRawConsumer>();

                rider.UsingKafka((ctx, k) =>
                {
                    var bootstrapServers = configuration["Kafka:Connections:Default"]
                                           ?? configuration["Kafka:Connections:Default:BootstrapServers"]
                                           ?? configuration["Kafka:BootstrapServers"]
                                           ?? "localhost:9092";

                    k.Host(bootstrapServers, h =>
                    {
                        var producerSection = configuration.GetSection("Kafka:Producer");
                        var consumerSection = configuration.GetSection("Kafka:Consumer");

                        var saslUsername = consumerSection["SaslUsername"] ?? producerSection["SaslUsername"];
                        var saslPassword = consumerSection["SaslPassword"] ?? producerSection["SaslPassword"];
                        var saslMechanism = consumerSection["SaslMechanism"] ?? producerSection["SaslMechanism"];
                        var securityProtocol = consumerSection["SecurityProtocol"] ?? producerSection["SecurityProtocol"];

                        if (!string.IsNullOrEmpty(saslUsername))
                        {
                            h.UseSasl(s =>
                            {
                                s.Username = saslUsername;
                                s.Password = saslPassword;
                                if (Enum.TryParse<Confluent.Kafka.SaslMechanism>(saslMechanism, out var sm)) s.Mechanism = sm;
                                if (Enum.TryParse<Confluent.Kafka.SecurityProtocol>(securityProtocol, out var sp)) s.SecurityProtocol = sp;
                            });
                        }

                        var enableSsl = consumerSection["EnableSslCertificateVerification"] ?? producerSection["EnableSslCertificateVerification"];
                        if (bool.TryParse(enableSsl, out var enableSslValue) && !enableSslValue)
                        {
                            h.UseSsl(s =>
                            {
                                s.EnableCertificateVerification = false;
                            });
                        }
                    });

                    k.TopicEndpoint<FoodItemUpdatedEto>("catalog-events", "order-service-catalog-consumer", e =>
                    {
                        e.AutoOffsetReset = Confluent.Kafka.AutoOffsetReset.Earliest;
                        e.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(500)));
                        e.UseRawJsonSerializer();
                        e.ConfigureConsumer<CatalogEventConsumer>(ctx);
                    });

                    // Single consumer group for all fulfillment-events messages.
                    // The raw consumer reads the "eventType" field and routes accordingly,
                    // preventing stock.reserved from being deserialized as StockRejectedEto.
                    k.TopicEndpoint<FulfillmentRawMessage>("fulfillment-events", "order-service-fulfillment-consumer", e =>
                    {
                        e.AutoOffsetReset = Confluent.Kafka.AutoOffsetReset.Earliest;
                        e.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(500)));
                        e.UseRawJsonSerializer();
                        e.ConfigureConsumer<FulfillmentRawConsumer>(ctx);
                    });
                });
            });
        });
    }

    public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        await context.AddBackgroundWorkerAsync<RefundReconciliationWorker>();
    }
}
