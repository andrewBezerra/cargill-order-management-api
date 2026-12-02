using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.Orders.ConfirmOrder;

/// <summary>
/// Asynchronous processing of a placed order, run by the worker. A system command: it has no user, so it is
/// never exposed through the API.
/// </summary>
public sealed record ConfirmOrderCommand(Guid OrderId) : ICommand<ConfirmOrderOutcome>;

public enum ConfirmOrderOutcome
{
    /// <summary>The order moved from Pending to Confirmed.</summary>
    Confirmed,

    /// <summary>
    /// The order had already left Pending (cancelled meanwhile, or the message was delivered twice). Nothing
    /// changed, which makes the consumer idempotent.
    /// </summary>
    Skipped,
}

public sealed class ConfirmOrderCommandHandler(
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ConfirmOrderCommand, ConfirmOrderOutcome>
{
    public async Task<Result<ConfirmOrderOutcome>> HandleAsync(ConfirmOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.FindByIdAsync(command.OrderId, cancellationToken);
        if (order is null)
        {
            return OrderApplicationErrors.NotFound;
        }

        if (order.Status != OrderStatus.Pending)
        {
            return ConfirmOrderOutcome.Skipped;
        }

        var confirmed = order.Confirm(clock.GetUtcNow());
        if (!confirmed.IsSuccess)
        {
            return confirmed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ConfirmOrderOutcome.Confirmed;
    }
}
