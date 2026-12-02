using Microsoft.EntityFrameworkCore;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Products;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
/// Query side: no tracking, no aggregate behaviour, only the columns the response needs.
/// </summary>
internal sealed class OrderReadStore(OrderManagementDbContext db) : IOrderReadStore
{
    public async Task<OrderResponse?> GetByNumberAsync(OrderNumber number, CancellationToken cancellationToken)
    {
        var row = await Project(db.Orders.AsNoTracking().Where(order => order.Number == number))
            .SingleOrDefaultAsync(cancellationToken);
        return row?.ToResponse();
    }

    /// <summary>
    /// Offset pagination, as the contract asks for (<c>page</c>, <c>pageSize</c>). The composite index on
    /// (customer_id, created_at DESC, id DESC) serves both the count and the page; deep pages still scan the
    /// skipped rows, which is the known cost of offset paging (see the trade-offs document).
    /// </summary>
    public async Task<PagedResponse<OrderResponse>> ListByCustomerAsync(CustomerId customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var customerOrders = db.Orders.AsNoTracking().Where(order => order.CustomerId == customerId);

        var totalCount = await customerOrders.CountAsync(cancellationToken);
        var rows = totalCount == 0
            ? []
            : await Project(customerOrders
                    .OrderByDescending(order => order.CreatedAt)
                    .ThenByDescending(order => order.Id)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize))
                .ToListAsync(cancellationToken);

        return new PagedResponse<OrderResponse>([.. rows.Select(row => row.ToResponse())], page, pageSize, totalCount);
    }

    private static IQueryable<OrderRow> Project(IQueryable<Order> orders) =>
        orders.Select(order => new OrderRow(
            order.Number,
            order.CustomerId,
            order.Status,
            order.TotalAmount,
            order.CreatedAt,
            order.Items.OrderBy(item => item.LineNumber).Select(item => new OrderItemRow(item.ProductCode, item.Quantity, item.UnitPrice, item.Subtotal)).ToList()));

    private sealed record OrderRow(
        OrderNumber Number,
        CustomerId CustomerId,
        OrderStatus Status,
        decimal TotalAmount,
        DateTimeOffset CreatedAt,
        List<OrderItemRow> Items)
    {
        public OrderResponse ToResponse() => new(
            Number.Value,
            CustomerId.Value,
            Status,
            Money.Normalize(TotalAmount),
            CreatedAt,
            [.. Items.Select(item => new OrderItemResponse(item.ProductCode.Value, item.Quantity, Money.Normalize(item.UnitPrice), Money.Normalize(item.Subtotal)))]);
    }

    private sealed record OrderItemRow(ProductCode ProductCode, int Quantity, decimal UnitPrice, decimal Subtotal);
}

internal sealed class ProductReadStore(OrderManagementDbContext db) : IProductReadStore
{
    public async Task<IReadOnlyList<ProductResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var products = await db.Products.AsNoTracking().OrderBy(product => product.Code).ToListAsync(cancellationToken);
        return [.. products.Select(p => new ProductResponse(p.Code.Value, p.Name, Money.Normalize(p.UnitPrice), p.StockQuantity, p.IsActive))];
    }
}
