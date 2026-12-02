using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.Orders.CancelOrder;

/// <summary>Cancels an order, if its status still allows it. Repeating it on a cancelled order is a no-op.</summary>
public sealed record CancelOrderCommand(string OrderId) : ICommand<OrderResponse>;

public sealed class CancelOrderCommandHandler(
    IUserContext user,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CancelOrderCommand, OrderResponse>
{
    public async Task<Result<OrderResponse>> HandleAsync(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        if (!OrderNumber.TryParse(command.OrderId, out var number))
        {
            return OrderApplicationErrors.NotFound;
        }

        var order = await orders.FindByNumberAsync(number, cancellationToken);
        if (order is null || !user.CanAccess(order.CustomerId))
        {
            return OrderApplicationErrors.NotFound;
        }

        var cancelled = order.Cancel(clock.GetUtcNow());
        if (!cancelled.IsSuccess)
        {
            return cancelled.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OrderResponse.From(order);
    }
}
