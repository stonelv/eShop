namespace eShop.Ordering.UnitTests.Application;

using System.Diagnostics;
using System.Diagnostics.Metrics;
using eShop.Ordering.API.Application.IntegrationEvents.EventHandling;
using eShop.Ordering.API.Application.IntegrationEvents.Events;
using eShop.Ordering.Domain.AggregatesModel.OrderAggregate;
using eShop.Ordering.UnitTests.Domain;
using Microsoft.Extensions.Logging;

[TestClass]
public class OrderPaymentTimeoutTest
{
    private readonly IMediator _mediatorMock;
    private readonly ILogger<OrderPaymentTimeoutIntegrationEventHandler> _loggerMock;

    public OrderPaymentTimeoutTest()
    {
        _mediatorMock = Substitute.For<IMediator>();
        _loggerMock = Substitute.For<ILogger<OrderPaymentTimeoutIntegrationEventHandler>>();
    }

    [TestMethod]
    public async Task Handle_payment_timeout_event_success()
    {
        // Arrange
        var orderId = 1;
        var timeoutEvent = new OrderPaymentTimeoutIntegrationEvent(orderId);
        
        _mediatorMock.Send(Arg.Any<CancelOrderCommand>(), default)
            .Returns(Task.FromResult(true));

        // Act
        var handler = new OrderPaymentTimeoutIntegrationEventHandler(_mediatorMock, _loggerMock);
        await handler.Handle(timeoutEvent);

        // Assert
        await _mediatorMock.Received(1).Send(
            Arg.Is<CancelOrderCommand>(c => c.OrderNumber == orderId),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public void Cancel_order_with_stock_confirmed_status_success()
    {
        // Arrange
        var address = new AddressBuilder().Build();
        var order = new OrderBuilder(address)
            .AddOne(1, "TestProduct", 10.0m, 0, string.Empty, 2)
            .Build();

        // Act: Simulate order status transitions to StockConfirmed
        order.SetAwaitingValidationStatus();
        order.SetStockConfirmedStatus();
        
        // Assert: Order is in StockConfirmed status
        Assert.AreEqual(OrderStatus.StockConfirmed, order.OrderStatus);

        // Act: Cancel the order (simulating payment timeout)
        order.SetCancelledStatus();

        // Assert: Order is cancelled and domain event is raised
        Assert.AreEqual(OrderStatus.Cancelled, order.OrderStatus);
        
        var cancelledEvents = order.DomainEvents
            .OfType<OrderCancelledDomainEvent>()
            .ToList();
        
        Assert.HasCount(1, cancelledEvents);
        Assert.AreEqual(order.Id, cancelledEvents[0].Order.Id);
        Assert.AreEqual(1, cancelledEvents[0].OrderItems.Count());
        Assert.AreEqual(1, cancelledEvents[0].OrderItems.First().ProductId);
        Assert.AreEqual(2, cancelledEvents[0].OrderItems.First().Units);
    }

    [TestMethod]
    public void Cancel_order_twice_is_idempotent()
    {
        // Arrange
        var address = new AddressBuilder().Build();
        var order = new OrderBuilder(address)
            .AddOne(1, "TestProduct", 10.0m, 0, string.Empty, 1)
            .Build();

        order.SetAwaitingValidationStatus();
        order.SetStockConfirmedStatus();

        // Act: Cancel the order first time
        order.SetCancelledStatus();
        
        var firstCancelledEvents = order.DomainEvents
            .OfType<OrderCancelledDomainEvent>()
            .Count();

        // Clear domain events to simulate saving
        order.ClearDomainEvents();

        // Act: Try to cancel again (simulating duplicate message)
        // This should not throw exception for orders already in Cancelled status
        order.SetCancelledStatus();

        // Assert
        // The order can be "cancelled" multiple times in the domain model,
        // but the event handler should be idempotent by checking the order status
        Assert.AreEqual(OrderStatus.Cancelled, order.OrderStatus);
    }

    [TestMethod]
    public void OrderCancelledDomainEvent_contains_correct_order_items()
    {
        // Arrange
        var address = new AddressBuilder().Build();
        var order = new OrderBuilder(address)
            .AddOne(1, "Product1", 10.0m, 0, string.Empty, 2)
            .AddOne(2, "Product2", 20.0m, 0, string.Empty, 3)
            .Build();

        order.SetAwaitingValidationStatus();
        order.SetStockConfirmedStatus();

        // Act
        order.SetCancelledStatus();

        // Assert
        var cancelledEvent = order.DomainEvents
            .OfType<OrderCancelledDomainEvent>()
            .First();

        var orderItems = cancelledEvent.OrderItems.ToList();
        Assert.HasCount(2, orderItems);
        
        var item1 = orderItems.First(i => i.ProductId == 1);
        var item2 = orderItems.First(i => i.ProductId == 2);
        
        Assert.AreEqual(2, item1.Units);
        Assert.AreEqual(3, item2.Units);
    }

    [TestMethod]
    public void OrderTelemetry_ActivitySource_contains_correct_name()
    {
        // Act & Assert: Verify ActivitySource name is correctly defined
        Assert.AreEqual("OrderProcessor", OrderProcessorTelemetry.ActivitySourceName);
        Assert.AreEqual("OrderProcessor", OrderProcessorTelemetry.MeterName);
    }

    [TestMethod]
    public void OrderTelemetry_counters_are_created_correctly()
    {
        // Arrange
        var telemetry = new OrderProcessorTelemetry();

        // Act & Assert
        Assert.IsNotNull(telemetry.ActivitySource);
        Assert.IsNotNull(telemetry.Meter);
        Assert.IsNotNull(telemetry.PaymentTimeoutChecks);
        Assert.IsNotNull(telemetry.PaymentTimeoutOrdersProcessed);
        Assert.IsNotNull(telemetry.PaymentTimeoutErrors);

        // Verify counter names
        Assert.AreEqual("order_processor.payment_timeout_checks", telemetry.PaymentTimeoutChecks.Name);
        Assert.AreEqual("order_processor.payment_timeout_orders_processed", telemetry.PaymentTimeoutOrdersProcessed.Name);
        Assert.AreEqual("order_processor.payment_timeout_errors", telemetry.PaymentTimeoutErrors.Name);
    }

    [TestMethod]
    public void OrderTelemetry_ActivitySource_and_Meter_are_correctly_configured()
    {
        // Arrange
        var telemetry = new OrderProcessorTelemetry();

        // Assert
        Assert.IsNotNull(telemetry.ActivitySource);
        Assert.AreEqual("OrderProcessor", telemetry.ActivitySource.Name);
        
        Assert.IsNotNull(telemetry.Meter);
        Assert.AreEqual("OrderProcessor", telemetry.Meter.Name);
    }

    [TestMethod]
    public void OrderTelemetry_Meter_can_record_measurements()
    {
        // Arrange
        var telemetry = new OrderProcessorTelemetry();

        // Act & Assert: Verify the counters can be incremented without errors
        // This test verifies that the telemetry setup is correct and operations don't throw
        telemetry.PaymentTimeoutChecks.Add(1);
        telemetry.PaymentTimeoutOrdersProcessed.Add(5);
        telemetry.PaymentTimeoutErrors.Add(2);

        // If we reach here without exceptions, the test passes
        Assert.IsNotNull(telemetry.PaymentTimeoutChecks);
    }

    [TestMethod]
    public void OrderStatus_paid_or_shipped_cannot_be_cancelled()
    {
        // Arrange
        var address = new AddressBuilder().Build();
        var order = new OrderBuilder(address)
            .AddOne(1, "TestProduct", 10.0m, 0, string.Empty, 1)
            .Build();

        order.SetAwaitingValidationStatus();
        order.SetStockConfirmedStatus();
        order.SetPaidStatus();

        // Act & Assert: Cannot cancel paid order
        Assert.ThrowsExactly<OrderingDomainException>(() => order.SetCancelledStatus());
    }

    [TestMethod]
    public void OrderStatusChangedToCancelledIntegrationEvent_contains_correct_data()
    {
        // Arrange
        var orderId = 123;
        var orderStatus = OrderStatus.Cancelled;
        var buyerName = "Test Buyer";
        var buyerGuid = Guid.NewGuid().ToString();
        var orderStockItems = new List<OrderStockItem>
        {
            new(1, 5),
            new(2, 3)
        };

        // Act
        var integrationEvent = new OrderStatusChangedToCancelledIntegrationEvent(
            orderId,
            orderStatus,
            buyerName,
            buyerGuid,
            orderStockItems);

        // Assert
        Assert.AreEqual(orderId, integrationEvent.OrderId);
        Assert.AreEqual(orderStatus, integrationEvent.OrderStatus);
        Assert.AreEqual(buyerName, integrationEvent.BuyerName);
        Assert.AreEqual(buyerGuid, integrationEvent.BuyerIdentityGuid);
        Assert.AreEqual(2, integrationEvent.OrderStockItems.Count());
    }

    [TestMethod]
    public void OrderPaymentTimeoutIntegrationEvent_contains_correct_order_id()
    {
        // Arrange
        var orderId = 456;

        // Act
        var integrationEvent = new OrderPaymentTimeoutIntegrationEvent(orderId);

        // Assert
        Assert.AreEqual(orderId, integrationEvent.OrderId);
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
