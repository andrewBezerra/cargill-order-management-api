using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    private static readonly string StatusValues = string.Join(", ", Enum.GetNames<OrderStatus>().Select(name => $"'{name}'"));

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", table =>
        {
            table.HasCheckConstraint("ck_orders_total_amount_non_negative", "total_amount >= 0");
            table.HasCheckConstraint("ck_orders_status", $"status IN ({StatusValues})");
        });

        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).ValueGeneratedNever();

        builder.Property(order => order.Number).HasConversion(Converters.OrderNumber).HasMaxLength(24);
        builder.HasIndex(order => order.Number).IsUnique();

        builder.Property(order => order.CustomerId).HasConversion(Converters.CustomerId).HasMaxLength(Identifier.MaxLength);
        builder.Property(order => order.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(order => order.TotalAmount).HasPrecision(18, Money.Scale);

        // Optimistic concurrency on PostgreSQL's xmin system column: no extra column, bumped on every update.
        builder.Property<uint>("RowVersion").HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        // Covers "list a customer's orders, newest first" (filter + order + stable tiebreaker) without a sort step.
        builder.HasIndex(order => new { order.CustomerId, order.CreatedAt, order.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_orders_customer_id_created_at_id");

        builder.HasMany(order => order.Items)
            .WithOne()
            .HasForeignKey(item => item.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(order => order.DomainEvents);
        builder.Ignore(order => order.IsCancellable);
    }
}

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("order_items", table =>
        {
            table.HasCheckConstraint(
                "ck_order_items_quantity_range",
                $"quantity BETWEEN {OrderItem.MinQuantity} AND {OrderItem.MaxQuantity}");
            table.HasCheckConstraint("ck_order_items_unit_price_non_negative", "unit_price >= 0");
            table.HasCheckConstraint("ck_order_items_subtotal", "subtotal = unit_price * quantity");
            table.HasCheckConstraint("ck_order_items_line_number_positive", "line_number >= 1");
        });

        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.ProductCode).HasConversion(Converters.ProductCode).HasMaxLength(Identifier.MaxLength);
        builder.Property(item => item.UnitPrice).HasPrecision(18, Money.Scale);
        builder.Property(item => item.Subtotal).HasPrecision(18, Money.Scale);

        // A product appears once per order; this also serves the foreign key lookups by order_id.
        builder.HasIndex(item => new { item.OrderId, item.ProductCode }).IsUnique();
        builder.HasIndex(item => new { item.OrderId, item.LineNumber }).IsUnique();
    }
}
