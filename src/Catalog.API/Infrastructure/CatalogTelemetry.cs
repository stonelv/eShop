namespace eShop.Catalog.API.Infrastructure;

using System.Diagnostics;
using System.Diagnostics.Metrics;

public class CatalogTelemetry
{
    public static string ActivitySourceName = "Catalog.API";
    public static string MeterName = "Catalog.API";

    public ActivitySource ActivitySource { get; } = new(ActivitySourceName);
    public Meter Meter { get; } = new(MeterName);

    public Counter<long> OrderCancelledEventsProcessed { get; }
    public Counter<long> OrderCancelledEventsSkipped { get; }
    public Counter<long> OrderCancelledErrors { get; }
    public Counter<long> StockRestoredUnits { get; }

    public CatalogTelemetry()
    {
        OrderCancelledEventsProcessed = Meter.CreateCounter<long>(
            "catalog.order_cancelled_events_processed",
            description: "Number of order cancelled events processed");

        OrderCancelledEventsSkipped = Meter.CreateCounter<long>(
            "catalog.order_cancelled_events_skipped",
            description: "Number of order cancelled events skipped (already processed)");

        OrderCancelledErrors = Meter.CreateCounter<long>(
            "catalog.order_cancelled_errors",
            description: "Number of errors during order cancelled processing");

        StockRestoredUnits = Meter.CreateCounter<long>(
            "catalog.stock_restored_units",
            description: "Total number of stock units restored");
    }
}
