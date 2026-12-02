using OrderManagement.Application.Abstractions.Messaging;

namespace OrderManagement.Application.Orders.CreateOrder;

/// <summary>Places an order. <see cref="IdempotencyKey"/> makes repeated deliveries of the same request safe.</summary>
public sealed record CreateOrderCommand(string CustomerId, IReadOnlyList<CreateOrderItem> Items, string IdempotencyKey)
    : ICommand<CreateOrderResult>;

/// <summary>One requested line. Prices are never taken from the request.</summary>
public sealed record CreateOrderItem(string ProductId, int Quantity);

/// <summary>The order, and whether it was replayed from an earlier request with the same key.</summary>
public sealed record CreateOrderResult(OrderResponse Order, bool Replayed);
