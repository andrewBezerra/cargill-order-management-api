using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.Orders;

/// <summary>An order as the API returns it. Field names and shapes follow the contract example exactly.</summary>
/// <param name="Id">Public order number, such as <c>ORD-10001</c>.</param>
/// <param name="CustomerId">Owner of the order, such as <c>CUST-1001</c>.</param>
/// <param name="Status">Current lifecycle status.</param>
/// <param name="TotalAmount">Sum of the item subtotals, calculated by the server.</param>
/// <param name="CreatedAt">When the order was placed (UTC).</param>
/// <param name="Items">The ordered products with the prices charged.</param>
public sealed record OrderResponse(
    string Id,
    string CustomerId,
    OrderStatus Status,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderItemResponse> Items)
{
    public static OrderResponse From(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new OrderResponse(
            order.Number.Value,
            order.CustomerId.Value,
            order.Status,
            order.TotalAmount,
            order.CreatedAt,
            [.. order.Items.Select(item => new OrderItemResponse(item.ProductCode.Value, item.Quantity, item.UnitPrice, item.Subtotal))]);
    }
}

/// <summary>A line of an order.</summary>
/// <param name="ProductId">Product code, such as <c>PROD-001</c>.</param>
/// <param name="Quantity">Units ordered.</param>
/// <param name="UnitPrice">Catalog price when the order was placed.</param>
/// <param name="Subtotal"><paramref name="UnitPrice"/> times <paramref name="Quantity"/>.</param>
public sealed record OrderItemResponse(string ProductId, int Quantity, decimal UnitPrice, decimal Subtotal);

/// <summary>One page of results.</summary>
/// <param name="Items">The results on this page.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Maximum results per page.</param>
/// <param name="TotalCount">Results across all pages.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>Number of pages for <see cref="TotalCount"/> at this <see cref="PageSize"/>.</summary>
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
