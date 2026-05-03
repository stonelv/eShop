namespace eShop.OrderProcessor.Events;

using eShop.EventBus.Events;

public record OrderPaymentTimeoutIntegrationEvent : IntegrationEvent
{
    public int OrderId { get; }

    public OrderPaymentTimeoutIntegrationEvent(int orderId) =>
        OrderId = orderId;
}
