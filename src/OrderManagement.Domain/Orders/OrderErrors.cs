using OrderManagement.Domain.Common;

namespace OrderManagement.Domain.Orders;

public static class OrderErrors
{
    public static Error NotCancellable(OrderNumber number, OrderStatus status) =>
        Error.Conflict("order.not_cancellable", $"Order {number} is {status} and can no longer be cancelled.");

    public static Error InvalidTransition(OrderNumber number, OrderStatus from, OrderStatus to) =>
        Error.Conflict("order.invalid_transition", $"Order {number} cannot move from {from} to {to}.");
}
