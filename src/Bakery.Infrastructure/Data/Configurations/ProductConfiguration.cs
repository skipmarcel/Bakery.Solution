using Bakery.Core.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bakery.Infrastructure.Data.Configurations;

/// <summary>
/// Database mapping rules for Product ("Fluent API"). Kept here, not as attributes
/// on the class, so Bakery.Core stays free of database concerns.
/// </summary>
public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Sku).HasMaxLength(64).IsRequired();
        builder.HasIndex(p => p.Sku).IsUnique();

        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(2000);
        builder.Property(p => p.ImageUrl).HasMaxLength(1000);
        builder.Property(p => p.UnitPrice).HasPrecision(10, 2);

        // Starter data, matching the prices from the original console app.
        builder.HasData(
            new { Id = 1, Sku = "BREAD-LOAF", Name = "Bread Loaf", UnitPrice = 5.00m, Description = (string?)"Fresh-baked loaf.", ImageUrl = (string?)null, IsActive = true },
            new { Id = 2, Sku = "FRUIT-PASTRY", Name = "Fruit Pastry", UnitPrice = 2.00m, Description = (string?)"Seasonal fruit pastry.", ImageUrl = (string?)null, IsActive = true });
    }
}
