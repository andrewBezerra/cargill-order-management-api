using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.Orders.GetOrder;

/// <summary>Reads one order by its public number.</summary>
public sealed record GetOrderQuery(string OrderId) : IQuery<OrderResponse>;

public sealed class GetOrderQueryHandler(IUserContext user, IOrderReadStore readStore) : IQueryHandler<GetOrderQuery, OrderResponse>
{
    public async Task<Result<OrderResponse>> HandleAsync(GetOrderQuery query, CancellationToken cancellationToken)
    {
        if (!OrderNumber.TryParse(query.OrderId, out var number))
        {
            return OrderApplicationErrors.NotFound;
        }

        var order = await readStore.GetByNumberAsync(number, cancellationToken);
        return order is not null && user.CanAccess(order.CustomerId)
            ? order
            : OrderApplicationErrors.NotFound;
    }
}
