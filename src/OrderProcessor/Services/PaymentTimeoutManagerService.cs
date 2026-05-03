using eShop.EventBus.Abstractions;
using eShop.OrderProcessor.Events;
using Microsoft.Extensions.Options;
using Npgsql;

namespace eShop.OrderProcessor.Services;

public class PaymentTimeoutManagerService(
    IOptions<BackgroundTaskOptions> options,
    IEventBus eventBus,
    ILogger<PaymentTimeoutManagerService> logger,
    NpgsqlDataSource dataSource) : BackgroundService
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

            await CheckPaymentTimeoutOrders();

            await Task.Delay(delayTime, stoppingToken);
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("PaymentTimeoutManagerService background task is stopping.");
        }
    }

    private async Task CheckPaymentTimeoutOrders()
    {
        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Checking payment timeout orders");
        }

        var orderIds = await GetPaymentTimeoutOrders();

        foreach (var orderId in orderIds)
        {
            var paymentTimeoutEvent = new OrderPaymentTimeoutIntegrationEvent(orderId);

            logger.LogInformation("Publishing integration event: {IntegrationEventId} - ({@IntegrationEvent})", paymentTimeoutEvent.Id, paymentTimeoutEvent);

            await eventBus.PublishAsync(paymentTimeoutEvent);
        }
    }

    private async ValueTask<List<int>> GetPaymentTimeoutOrders()
    {
        try
        {
            using var conn = dataSource.CreateConnection();
            using var command = conn.CreateCommand();
            command.CommandText = """
                SELECT "Id"
                FROM ordering.orders
                WHERE CURRENT_TIMESTAMP - "OrderDate" >= @PaymentTimeoutTime AND "OrderStatus" = 'StockConfirmed'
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
        }

        return [];
    }
}
