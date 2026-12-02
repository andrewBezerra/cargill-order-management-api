using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Products;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", table =>
        {
            table.HasCheckConstraint("ck_products_unit_price_non_negative", "unit_price >= 0");
            table.HasCheckConstraint("ck_products_stock_quantity_non_negative", "stock_quantity >= 0");
        });

        builder.HasKey(product => product.Id);
        builder.Property(product => product.Id).ValueGeneratedNever();
        builder.Property(product => product.Code).HasConversion(Converters.ProductCode).HasMaxLength(Identifier.MaxLength);
        builder.HasIndex(product => product.Code).IsUnique();
        builder.Property(product => product.Name).HasMaxLength(200);
        builder.Property(product => product.UnitPrice).HasPrecision(18, Money.Scale);

        builder.HasData(CatalogSeed.Products);
    }
}

/// <summary>
/// Sample catalog. PROD-001 and PROD-002 match the brief's example (50.00 each); the others cover the
/// out-of-stock and inactive cases.
/// </summary>
internal static class CatalogSeed
{
    public static readonly Product[] Products =
    [
        Product.Create(new Guid("0193a0a0-0000-7000-8000-000000000001"), ProductCode.Create("PROD-001"), "Wireless Mouse", 50.00m, 100),
        Product.Create(new Guid("0193a0a0-0000-7000-8000-000000000002"), ProductCode.Create("PROD-002"), "USB-C Hub", 50.00m, 50),
        Product.Create(new Guid("0193a0a0-0000-7000-8000-000000000003"), ProductCode.Create("PROD-003"), "Mechanical Keyboard", 120.00m, 25),
        Product.Create(new Guid("0193a0a0-0000-7000-8000-000000000004"), ProductCode.Create("PROD-004"), "Laptop Stand", 35.90m, 0),
        Product.Create(new Guid("0193a0a0-0000-7000-8000-000000000005"), ProductCode.Create("PROD-005"), "HD Webcam", 89.99m, 10, isActive: false),
    ];
}
