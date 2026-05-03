namespace eShop.Catalog.API.Infrastructure.EntityConfigurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

class OrderCancelledProcessedEntityTypeConfiguration : IEntityTypeConfiguration<OrderCancelledProcessed>
{
    public void Configure(EntityTypeBuilder<OrderCancelledProcessed> builder)
    {
        builder.ToTable("order_cancelled_processed");

        builder.HasKey(ocp => ocp.OrderId);

        builder.Property(ocp => ocp.OrderId)
            .IsRequired();

        builder.Property(ocp => ocp.ProcessedAt)
            .IsRequired();
    }
}
