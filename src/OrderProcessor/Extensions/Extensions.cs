using System.Text.Json.Serialization;
using eShop.OrderProcessor.Events;
using eShop.OrderProcessor.Services;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace eShop.OrderProcessor.Extensions;

public static class Extensions
{
    public static void AddApplicationServices(this IHostApplicationBuilder builder)
    {
        builder.AddRabbitMqEventBus("eventbus")
               .ConfigureJsonOptions(options => options.TypeInfoResolverChain.Add(IntegrationEventContext.Default));

        builder.AddNpgsqlDataSource("orderingdb");

        builder.Services.AddOptions<BackgroundTaskOptions>()
            .BindConfiguration(nameof(BackgroundTaskOptions));

        builder.Services.AddSingleton<OrderProcessorTelemetry>();

        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing =>
            {
                tracing.AddSource(OrderProcessorTelemetry.ActivitySourceName);
            })
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(OrderProcessorTelemetry.MeterName);
            });

        builder.Services.AddHostedService<GracePeriodManagerService>();
        builder.Services.AddHostedService<PaymentTimeoutManagerService>();
    }
}

[JsonSerializable(typeof(GracePeriodConfirmedIntegrationEvent))]
[JsonSerializable(typeof(OrderPaymentTimeoutIntegrationEvent))]
partial class IntegrationEventContext : JsonSerializerContext
{

}
