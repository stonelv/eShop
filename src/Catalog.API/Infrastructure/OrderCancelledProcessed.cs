namespace eShop.Catalog.API.Infrastructure;

public class OrderCancelledProcessed
{
    public int OrderId { get; set; }
    public DateTime ProcessedAt { get; set; }
}
