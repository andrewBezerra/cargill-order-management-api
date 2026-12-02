using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Products;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Application.UnitTests;

internal sealed class FakeUser(string? customerId, bool isAdmin = false) : IUserContext
{
    public string? CustomerId { get; } = customerId;

    public bool IsAdmin { get; } = isAdmin;
}

internal sealed class InMemoryOrders : IOrderRepository, IOrderReadStore
{
    public List<Order> Items { get; } = [];

    public Task<Order?> FindByNumberAsync(OrderNumber number, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(order => order.Number == number));

    public Task<Order?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(order => order.Id == id));

    public void Add(Order order) => Items.Add(order);

    public Task<OrderResponse?> GetByNumberAsync(OrderNumber number, CancellationToken cancellationToken) =>
        Task.FromResult(Items.Where(order => order.Number == number).Select(OrderResponse.From).SingleOrDefault());

    public Task<PagedResponse<OrderResponse>> ListByCustomerAsync(CustomerId customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var all = Items.Where(order => order.CustomerId == customerId).OrderByDescending(order => order.CreatedAt).ToList();
        var pageItems = all.Skip((page - 1) * pageSize).Take(pageSize).Select(OrderResponse.From).ToList();
        return Task.FromResult(new PagedResponse<OrderResponse>(pageItems, page, pageSize, all.Count));
    }
}

internal sealed class InMemoryProducts : IProductRepository, IProductReadStore
{
    public List<Product> Items { get; } = [];

    public InMemoryProducts With(string code, decimal price, int stock, bool active = true)
    {
        Items.Add(Product.Create(Guid.CreateVersion7(), ProductCode.Create(code), $"Product {code}", price, stock, active));
        return this;
    }

    public Task<IReadOnlyList<Product>> GetByCodesAsync(IReadOnlyCollection<ProductCode> codes, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Product>>(Items.Where(product => codes.Contains(product.Code)).ToList());

    public Task<IReadOnlyList<ProductResponse>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProductResponse>>(
            Items.Select(p => new ProductResponse(p.Code.Value, p.Name, p.UnitPrice, p.StockQuantity, p.IsActive)).ToList());
}

internal sealed class InMemoryIdempotency : IIdempotencyStore
{
    public List<IdempotencyRecord> Items { get; } = [];

    public Task<IdempotencyRecord?> FindAsync(CustomerId customerId, string key, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(record => record.CustomerId == customerId && record.Key == key));

    public void Add(IdempotencyRecord record) => Items.Add(record);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult(Items.RemoveAll(record => record.IsExpired(now)));
}

internal sealed class SequenceNumbers : IOrderNumberGenerator
{
    private long _next = OrderNumber.FirstSequenceValue;

    public Task<OrderNumber> NextAsync(CancellationToken cancellationToken) =>
        Task.FromResult(OrderNumber.FromSequence(_next++));
}

/// <summary>Counts saves and can be told to fail the next one.</summary>
internal sealed class RecordingUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Exception? FailNextSaveWith { get; set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (FailNextSaveWith is { } failure)
        {
            FailNextSaveWith = null;
            throw failure;
        }

        SaveCount++;
        return Task.CompletedTask;
    }
}
