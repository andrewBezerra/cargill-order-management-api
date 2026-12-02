namespace OrderManagement.Domain.Orders;

/// <summary>Lifecycle of an order. The values are persisted as text, so renaming one is a migration.</summary>
public enum OrderStatus
{
    /// <summary>Created and waiting for asynchronous processing.</summary>
    Pending,

    /// <summary>Accepted by the asynchronous processing. Still cancellable.</summary>
    Confirmed,

    /// <summary>Handed over for delivery. No longer cancellable.</summary>
    Shipped,

    /// <summary>Received by the customer. No longer cancellable.</summary>
    Delivered,

    /// <summary>Cancelled by the customer. Final.</summary>
    Cancelled,
}
