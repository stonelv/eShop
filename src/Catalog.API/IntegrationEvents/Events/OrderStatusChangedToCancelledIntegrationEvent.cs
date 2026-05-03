namespace eShop.Catalog.API.IntegrationEvents.Events;

public record OrderStatusChangedToCancelledIntegrationEvent(int OrderId, IEnumerable<OrderStockItem> OrderStockItems) : IntegrationEvent;
