namespace eShop.Ordering.Infrastructure.Idempotency;

public class PaymentTimeoutProcessed
{
    public int OrderId { get; set; }
    public DateTime ProcessedAt { get; set; }
}
