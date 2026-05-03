namespace eShop.Catalog.API.IntegrationEvents.EventHandling;

public class OrderStatusChangedToCancelledIntegrationEventHandler(
    CatalogContext catalogContext,
    ILogger<OrderStatusChangedToCancelledIntegrationEventHandler> logger) :
    IIntegrationEventHandler<OrderStatusChangedToCancelledIntegrationEvent>
{
    public async Task Handle(OrderStatusChangedToCancelledIntegrationEvent @event)
    {
        logger.LogInformation("Handling integration event: {IntegrationEventId} - ({@IntegrationEvent})", @event.Id, @event);

        foreach (var orderStockItem in @event.OrderStockItems)
        {
            var catalogItem = await catalogContext.CatalogItems.FindAsync(orderStockItem.ProductId);
            if (catalogItem is not null)
            {
                logger.LogInformation("Restoring stock for product {ProductId}: adding {Units} units", 
                    orderStockItem.ProductId, orderStockItem.Units);
                
                catalogItem.AddStock(orderStockItem.Units);
            }
        }

        await catalogContext.SaveChangesAsync();
        
        logger.LogInformation("Stock restored for cancelled order {OrderId}", @event.OrderId);
    }
}
