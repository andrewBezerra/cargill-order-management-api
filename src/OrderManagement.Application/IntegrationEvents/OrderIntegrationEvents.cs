using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.IntegrationEvents;

/// <summary>
/// Published when an order is placed. This is a public message contract: it carries only primitives, so its
/// wire format does not change when domain types do.
/// </summary>
public sealed record OrderPlacedIntegrationEvent(Guid OrderId, string OrderNumber, string CustomerId, decimal TotalAmount, DateTimeOffset OccurredAt);

/// <summary>Published when an order is cancelled.</summary>
public sealed record OrderCancelledIntegrationEvent(Guid OrderId, string OrderNumber, string CustomerId, string PreviousStatus, DateTimeOffset OccurredAt);

/// <summary>Translates domain events into the messages other processes subscribe to.</summary>
public static class IntegrationEventMapper
{
    /// <summary>Returns the message for <paramref name="domainEvent"/>, or null when it is internal only.</summary>
    public static object? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        OrderPlaced e => new OrderPlacedIntegrationEvent(e.OrderId, e.OrderNumber.Value, e.CustomerId.Value, e.TotalAmount, e.OccurredAt),
        OrderCancelled e => new OrderCancelledIntegrationEvent(e.OrderId, e.OrderNumber.Value, e.CustomerId.Value, e.PreviousStatus.ToString(), e.OccurredAt),
        _ => null,
    };
}
