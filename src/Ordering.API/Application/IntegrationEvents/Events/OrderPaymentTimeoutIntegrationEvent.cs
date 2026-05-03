namespace eShop.Ordering.API.Application.IntegrationEvents.Events;

public record OrderPaymentTimeoutIntegrationEvent : IntegrationEvent
{
    public int OrderId { get; }

    public OrderPaymentTimeoutIntegrationEvent(int orderId) =>
        OrderId = orderId;
}
