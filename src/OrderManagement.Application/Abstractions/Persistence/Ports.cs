using OrderManagement.Application.Orders;
using OrderManagement.Application.Products;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Application.Abstractions.Persistence;

/// <summary>Write-side access to the order aggregate.</summary>
public interface IOrderRepository
{
    Task<Order?> FindByNumberAsync(OrderNumber number, CancellationToken cancellationToken);

    Task<Order?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    void Add(Order order);
}

/// <summary>Reads catalog products to price and check an order.</summary>
public interface IProductRepository
{
    Task<IReadOnlyList<Product>> GetByCodesAsync(IReadOnlyCollection<ProductCode> codes, CancellationToken cancellationToken);
}

/// <summary>Issues the next public order number from a database sequence.</summary>
public interface IOrderNumberGenerator
{
    Task<OrderNumber> NextAsync(CancellationToken cancellationToken);
}

/// <summary>Stores the outcome of each <c>Idempotency-Key</c>, written in the same save as the order.</summary>
public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(CustomerId customerId, string key, CancellationToken cancellationToken);

    void Add(IdempotencyRecord record);

    /// <summary>Deletes expired keys and returns how many were removed.</summary>
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>
/// Read side of orders. Projects straight to response models, without loading the aggregate or tracking
/// changes: the query half of CQRS.
/// </summary>
public interface IOrderReadStore
{
    Task<OrderResponse?> GetByNumberAsync(OrderNumber number, CancellationToken cancellationToken);

    Task<PagedResponse<OrderResponse>> ListByCustomerAsync(CustomerId customerId, int page, int pageSize, CancellationToken cancellationToken);
}

/// <summary>Read side of the catalog.</summary>
public interface IProductReadStore
{
    Task<IReadOnlyList<ProductResponse>> ListAsync(CancellationToken cancellationToken);
}
