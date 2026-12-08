using Bakery.Core.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bakery.Infrastructure.Data.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Subtotal).HasPrecision(10, 2);
        builder.Property(o => o.DiscountTotal).HasPrecision(10, 2);
        builder.Property(o => o.Total).HasPrecision(10, 2);
        builder.Property(o => o.AmountTendered).HasPrecision(10, 2);
        builder.Property(o => o.ChangeGiven).HasPrecision(10, 2);
        builder.Ignore(o => o.IsPaid); // calculated from PaidAt, not stored

        // One order has many lines. Deleting an order deletes its lines.
        builder.HasMany(o => o.Lines)
            .WithOne()
            .HasForeignKey(l => l.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        // Lines is a read-only property backed by the private _lines field; tell EF to use the field.
        builder.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("OrderLines");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Sku).HasMaxLength(64).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(10, 2);
        builder.Property(l => l.Discount).HasPrecision(10, 2);
        builder.Property(l => l.LineTotal).HasPrecision(10, 2);
    }
}
