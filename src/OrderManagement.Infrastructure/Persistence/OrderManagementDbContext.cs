using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
/// The service's database. Wolverine's envelope tables are added to this model at runtime (outside migrations), so
/// outbox messages are saved by the same <c>SaveChanges</c> as the data that produced them.
/// </summary>
public sealed class OrderManagementDbContext(DbContextOptions<OrderManagementDbContext> options) : DbContext(options)
{
    public const string Schema = "orders";
    public const string OrderNumberSequence = "order_number_seq";

    /// <summary>The sequence with its schema, as <c>nextval</c> expects it.</summary>
    public const string QualifiedOrderNumberSequence = Schema + "." + OrderNumberSequence;

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasSequence<long>(OrderNumberSequence).StartsAt(OrderNumber.FirstSequenceValue);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderManagementDbContext).Assembly);
    }
}
