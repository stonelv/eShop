namespace eShop.Ordering.Infrastructure.EntityConfigurations;

using eShop.Ordering.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

class PaymentTimeoutProcessedEntityTypeConfiguration : IEntityTypeConfiguration<PaymentTimeoutProcessed>
{
    public void Configure(EntityTypeBuilder<PaymentTimeoutProcessed> builder)
    {
        builder.ToTable("payment_timeout_processed");

        builder.HasKey(ptp => ptp.OrderId);

        builder.Property(ptp => ptp.OrderId)
            .IsRequired();

        builder.Property(ptp => ptp.ProcessedAt)
            .IsRequired();
    }
}
