using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Infrastructure.Persistence;

internal sealed class OrderRepository(OrderManagementDbContext db) : IOrderRepository
{
    public Task<Order?> FindByNumberAsync(OrderNumber number, CancellationToken cancellationToken) =>
        WithItems().SingleOrDefaultAsync(order => order.Number == number, cancellationToken);

    public Task<Order?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        WithItems().SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

    private IQueryable<Order> WithItems() => db.Orders.Include(order => order.Items.OrderBy(item => item.LineNumber));

    public void Add(Order order) => db.Orders.Add(order);
}

internal sealed class ProductRepository(OrderManagementDbContext db) : IProductRepository
{
    /// <summary>Read without tracking: orders only read the catalog, they never change it.</summary>
    public async Task<IReadOnlyList<Product>> GetByCodesAsync(IReadOnlyCollection<ProductCode> codes, CancellationToken cancellationToken) =>
        await db.Products.AsNoTracking().Where(product => codes.Contains(product.Code)).ToListAsync(cancellationToken);
}

internal sealed class OrderNumberGenerator(OrderManagementDbContext db) : IOrderNumberGenerator
{
    /// <summary>
    /// Sequences are not transactional: a rolled-back order leaves a gap in the numbering. That is acceptable,
    /// since order numbers only need to be unique, not contiguous.
    /// </summary>
    public async Task<OrderNumber> NextAsync(CancellationToken cancellationToken)
    {
        var next = await db.Database
            .SqlQuery<long>($"SELECT nextval({OrderManagementDbContext.QualifiedOrderNumberSequence}::regclass) AS \"Value\"")
            .SingleAsync(cancellationToken);
        return OrderNumber.FromSequence(next);
    }
}

internal sealed class IdempotencyStore(OrderManagementDbContext db) : IIdempotencyStore
{
    public Task<IdempotencyRecord?> FindAsync(CustomerId customerId, string key, CancellationToken cancellationToken) =>
        db.IdempotencyKeys.SingleOrDefaultAsync(record => record.CustomerId == customerId && record.Key == key, cancellationToken);

    public void Add(IdempotencyRecord record) => db.IdempotencyKeys.Add(record);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.IdempotencyKeys.Where(record => record.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
}
