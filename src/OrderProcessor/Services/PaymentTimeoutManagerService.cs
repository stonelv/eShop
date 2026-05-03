using System.Diagnostics;
using System.Diagnostics.Metrics;
using eShop.EventBus.Abstractions;
using eShop.OrderProcessor.Events;
using Microsoft.Extensions.Options;
using Npgsql;

namespace eShop.OrderProcessor.Services;

public class PaymentTimeoutManagerService(
    IOptions<BackgroundTaskOptions> options,
    IEventBus eventBus,
    ILogger<PaymentTimeoutManagerService> logger,
    NpgsqlDataSource dataSource,
    OrderProcessorTelemetry telemetry) : BackgroundService
{
    private readonly BackgroundTaskOptions _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delayTime = TimeSpan.FromSeconds(_options.CheckUpdateTime);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("PaymentTimeoutManagerService is starting.");
            stoppingToken.Register(() => logger.LogDebug("PaymentTimeoutManagerService background task is stopping."));
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("PaymentTimeoutManagerService background task is doing background work.");
            }

            await CheckPaymentTimeoutOrders(stoppingToken);

            await Task.Delay(delayTime, stoppingToken);
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("PaymentTimeoutManagerService background task is stopping.");
        }
    }

    private async Task CheckPaymentTimeoutOrders(CancellationToken stoppingToken)
    {
        using var activity = telemetry.ActivitySource.StartActivity("CheckPaymentTimeoutOrders", ActivityKind.Internal);
        
        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Checking payment timeout orders");
        }

        var orderIds = await GetPaymentTimeoutOrders();
        activity?.SetTag("orders_found", orderIds.Count);
        telemetry.PaymentTimeoutChecks.Add(1);

        int processedCount = 0;
        int skippedCount = 0;

        foreach (var orderId in orderIds)
        {
            using var orderActivity = telemetry.ActivitySource.StartActivity("ProcessPaymentTimeoutOrder", ActivityKind.Internal);
            orderActivity?.SetTag("order_id", orderId);

            if (!await TryMarkOrderAsProcessedAsync(orderId))
            {
                logger.LogInformation("Order {OrderId} already processed, skipping", orderId);
                orderActivity?.SetTag("skipped", true);
                skippedCount++;
                continue;
            }

            var paymentTimeoutEvent = new OrderPaymentTimeoutIntegrationEvent(orderId);

            logger.LogInformation("Publishing integration event: {IntegrationEventId} - ({@IntegrationEvent})", paymentTimeoutEvent.Id, paymentTimeoutEvent);

            await eventBus.PublishAsync(paymentTimeoutEvent);
            
            telemetry.PaymentTimeoutOrdersProcessed.Add(1);
            logger.LogInformation("Order {OrderId} payment timeout event published", orderId);
            processedCount++;
        }

        activity?.SetTag("orders_processed", processedCount);
        activity?.SetTag("orders_skipped", skippedCount);
    }

    private async ValueTask<List<int>> GetPaymentTimeoutOrders()
    {
        try
        {
            using var conn = dataSource.CreateConnection();
            using var command = conn.CreateCommand();
            command.CommandText = """
                SELECT o."Id"
                FROM ordering.orders o
                LEFT JOIN ordering.payment_timeout_processed ptp ON o."Id" = ptp."OrderId"
                WHERE CURRENT_TIMESTAMP - o."OrderDate" >= @PaymentTimeoutTime 
                  AND o."OrderStatus" = 'StockConfirmed'
                  AND ptp."OrderId" IS NULL
                """;
            command.Parameters.AddWithValue("PaymentTimeoutTime", TimeSpan.FromMinutes(_options.PaymentTimeoutTime));

            List<int> ids = [];

            await conn.OpenAsync();
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                ids.Add(reader.GetInt32(0));
            }

            return ids;
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Fatal error establishing database connection");
            telemetry.PaymentTimeoutErrors.Add(1);
        }

        return [];
    }

    private async Task<bool> TryMarkOrderAsProcessedAsync(int orderId)
    {
        try
        {
            using var conn = dataSource.CreateConnection();
            using var command = conn.CreateCommand();
            command.CommandText = """
                INSERT INTO ordering.payment_timeout_processed ("OrderId", "ProcessedAt")
                VALUES (@OrderId, @ProcessedAt)
                ON CONFLICT ("OrderId") DO NOTHING
                """;
            command.Parameters.AddWithValue("OrderId", orderId);
            command.Parameters.AddWithValue("ProcessedAt", DateTime.UtcNow);

            await conn.OpenAsync();
            var rowsAffected = await command.ExecuteNonQueryAsync();

            return rowsAffected > 0;
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Error marking order {OrderId} as processed", orderId);
            telemetry.PaymentTimeoutErrors.Add(1);
            return false;
        }
    }
}

public class OrderProcessorTelemetry
{
    public static string ActivitySourceName = "OrderProcessor";
    public static string MeterName = "OrderProcessor";

    public ActivitySource ActivitySource { get; } = new(ActivitySourceName);
    public Meter Meter { get; } = new(MeterName);

    public Counter<long> PaymentTimeoutChecks { get; }
    public Counter<long> PaymentTimeoutOrdersProcessed { get; }
    public Counter<long> PaymentTimeoutErrors { get; }

    public OrderProcessorTelemetry()
    {
        PaymentTimeoutChecks = Meter.CreateCounter<long>(
            "order_processor.payment_timeout_checks",
            description: "Number of payment timeout checks performed");

        PaymentTimeoutOrdersProcessed = Meter.CreateCounter<long>(
            "order_processor.payment_timeout_orders_processed",
            description: "Number of orders processed for payment timeout");

        PaymentTimeoutErrors = Meter.CreateCounter<long>(
            "order_processor.payment_timeout_errors",
            description: "Number of errors during payment timeout processing");
    }
}
