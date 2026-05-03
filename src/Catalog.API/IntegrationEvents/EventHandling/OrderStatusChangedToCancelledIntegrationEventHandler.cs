namespace eShop.Catalog.API.IntegrationEvents.EventHandling;

using System.Diagnostics;
using eShop.Catalog.API.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

public class OrderStatusChangedToCancelledIntegrationEventHandler(
    CatalogContext catalogContext,
    ILogger<OrderStatusChangedToCancelledIntegrationEventHandler> logger,
    CatalogTelemetry telemetry) :
    IIntegrationEventHandler<OrderStatusChangedToCancelledIntegrationEvent>
{
    public async Task Handle(OrderStatusChangedToCancelledIntegrationEvent @event)
    {
        using var activity = telemetry.ActivitySource.StartActivity("HandleOrderCancelled", ActivityKind.Consumer);
        activity?.SetTag("order_id", @event.OrderId);
        activity?.SetTag("event_id", @event.Id);

        logger.LogInformation("Handling integration event: {IntegrationEventId} - ({@IntegrationEvent})", @event.Id, @event);

        // 1. Check if this order cancellation has already been processed (idempotency)
        var alreadyProcessed = await catalogContext.OrderCancelledProcessed
            .AnyAsync(ocp => ocp.OrderId == @event.OrderId);

        if (alreadyProcessed)
        {
            logger.LogInformation("Order {OrderId} cancellation already processed, skipping stock restoration", @event.OrderId);
            activity?.SetTag("skipped", true);
            telemetry.OrderCancelledEventsSkipped.Add(1);
            return;
        }

        // 2. Process cancellation in a transaction
        IDbContextTransaction? transaction = null;
        try
        {
            await using var connection = catalogContext.Database.GetDbConnection();
            await connection.OpenAsync();

            transaction = await catalogContext.Database.BeginTransactionAsync();

            // 3. Mark this order as processed first
            var processedRecord = new OrderCancelledProcessed
            {
                OrderId = @event.OrderId,
                ProcessedAt = DateTime.UtcNow
            };
            catalogContext.OrderCancelledProcessed.Add(processedRecord);

            // 4. Restore stock for each item
            long totalUnitsRestored = 0;
            foreach (var orderStockItem in @event.OrderStockItems)
            {
                var catalogItem = await catalogContext.CatalogItems.FindAsync(orderStockItem.ProductId);
                if (catalogItem is not null)
                {
                    logger.LogInformation("Restoring stock for product {ProductId}: adding {Units} units", 
                        orderStockItem.ProductId, orderStockItem.Units);
                    
                    catalogItem.AddStock(orderStockItem.Units);
                    totalUnitsRestored += orderStockItem.Units;
                    
                    activity?.AddEvent(new ActivityEvent("StockRestored", 
                        tags: new ActivityTagsCollection
                        {
                            { "product_id", orderStockItem.ProductId },
                            { "units", orderStockItem.Units }
                        }));
                }
            }

            // 5. Save all changes
            await catalogContext.SaveChangesAsync();
            await transaction.CommitAsync();

            telemetry.OrderCancelledEventsProcessed.Add(1);
            telemetry.StockRestoredUnits.Add(totalUnitsRestored);
            activity?.SetTag("units_restored", totalUnitsRestored);
            
            logger.LogInformation("Stock restored for cancelled order {OrderId}: {TotalUnits} units", 
                @event.OrderId, totalUnitsRestored);
        }
        catch (Exception ex)
        {
            if (transaction != null)
            {
                await transaction.RollbackAsync();
            }

            telemetry.OrderCancelledErrors.Add(1);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            
            logger.LogError(ex, "Error processing order cancellation for OrderId: {OrderId}", @event.OrderId);
            throw;
        }
    }
}
