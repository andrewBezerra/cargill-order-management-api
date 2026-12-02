using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.IntegrationEvents;
using OrderManagement.Application.Orders.ConfirmOrder;
using OrderManagement.Domain.Common;

namespace OrderManagement.Worker.Handlers;

/// <summary>
/// Asynchronous processing of a placed order. Here it confirms the order; in a real system this is where payment
/// authorisation or warehouse allocation would happen. Safe to run twice: only a Pending order is confirmed.
/// </summary>
public sealed partial class OrderPlacedHandler(ICommandDispatcher dispatcher, ILogger<OrderPlacedHandler> logger)
{
    public async Task HandleAsync(OrderPlacedIntegrationEvent message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var result = await dispatcher.DispatchAsync<ConfirmOrderCommand, ConfirmOrderOutcome>(new ConfirmOrderCommand(message.OrderId), cancellationToken);
        if (result.IsSuccess)
        {
            LogProcessed(logger, message.OrderNumber, result.Value);
            return;
        }

        // The outbox writes the event in the same transaction as the order, so a missing order is not expected.
        // Retrying would not make it appear: log and drop the message.
        if (result.Error.Type == ErrorType.NotFound)
        {
            LogMissing(logger, message.OrderNumber);
            return;
        }

        // Anything else is unexpected; throwing hands the message to the retry and dead-letter policy.
        throw new InvalidOperationException($"Confirming order {message.OrderNumber} failed with {result.Error.Code}.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderNumber} processed: {Outcome}")]
    private static partial void LogProcessed(ILogger logger, string orderNumber, ConfirmOrderOutcome outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderNumber} from an OrderPlaced event does not exist; message dropped")]
    private static partial void LogMissing(ILogger logger, string orderNumber);
}

/// <summary>
/// Reacts to cancellations. Stock is not reserved by this service (see the assumptions document), so there is
/// nothing to release: the event is recorded for traceability and as the hook for a future compensation.
/// </summary>
public sealed partial class OrderCancelledHandler(ILogger<OrderCancelledHandler> logger)
{
    public void Handle(OrderCancelledIntegrationEvent message)
    {
        ArgumentNullException.ThrowIfNull(message);
        LogCancelled(logger, message.OrderNumber, message.PreviousStatus);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderNumber} was cancelled (it was {PreviousStatus})")]
    private static partial void LogCancelled(ILogger logger, string orderNumber, string previousStatus);
}
