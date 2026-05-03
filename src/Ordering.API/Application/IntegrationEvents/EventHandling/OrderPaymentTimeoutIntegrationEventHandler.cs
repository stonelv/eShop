namespace eShop.Ordering.API.Application.IntegrationEvents.EventHandling;

public class OrderPaymentTimeoutIntegrationEventHandler(
    IMediator mediator,
    ILogger<OrderPaymentTimeoutIntegrationEventHandler> logger) : IIntegrationEventHandler<OrderPaymentTimeoutIntegrationEvent>
{
    public async Task Handle(OrderPaymentTimeoutIntegrationEvent @event)
    {
        logger.LogInformation("Handling integration event: {IntegrationEventId} - ({@IntegrationEvent})", @event.Id, @event);

        var command = new CancelOrderCommand(@event.OrderId);

        logger.LogInformation(
            "Sending command: {CommandName} - {IdProperty}: {CommandId} ({@Command})",
            command.GetGenericTypeName(),
            nameof(command.OrderNumber),
            command.OrderNumber,
            command);

        await mediator.Send(command);

        logger.LogInformation("Order {OrderId} cancelled due to payment timeout", @event.OrderId);
    }
}
