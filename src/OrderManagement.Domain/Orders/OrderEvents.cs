using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;

namespace OrderManagement.Domain.Orders;

public sealed record OrderPlaced(Guid OrderId, OrderNumber OrderNumber, CustomerId CustomerId, decimal TotalAmount, DateTimeOffset OccurredAt)
    : IDomainEvent;

public sealed record OrderConfirmed(Guid OrderId, OrderNumber OrderNumber, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record OrderCancelled(Guid OrderId, OrderNumber OrderNumber, CustomerId CustomerId, OrderStatus PreviousStatus, DateTimeOffset OccurredAt)
    : IDomainEvent;
