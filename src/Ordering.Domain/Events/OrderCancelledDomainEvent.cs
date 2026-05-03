namespace eShop.Ordering.Domain.Events;

public class OrderCancelledDomainEvent : INotification
{
    public Order Order { get; }
    public IEnumerable<OrderItem> OrderItems { get; }

    public OrderCancelledDomainEvent(Order order, IEnumerable<OrderItem> orderItems)
    {
        Order = order;
        OrderItems = orderItems;
    }
}

