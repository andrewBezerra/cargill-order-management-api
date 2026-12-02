using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;

namespace OrderManagement.Domain.Orders;

/// <summary>
/// The order aggregate. Every state change goes through a method here, so the lifecycle rules live in
/// one place:
/// <code>
/// Pending --> Confirmed --> Shipped --> Delivered
///    |            |
///    +------------+--> Cancelled
/// </code>
/// </summary>
public sealed class Order : AggregateRoot
{
    public const int MaxItems = 50;

    private readonly List<OrderItem> _items = [];

    private Order()
    {
    }

    public Guid Id { get; private set; }

    public OrderNumber Number { get; private set; }

    public CustomerId CustomerId { get; private set; }

    public OrderStatus Status { get; private set; }

    public decimal TotalAmount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();

    public bool IsCancellable => Status is OrderStatus.Pending or OrderStatus.Confirmed;

    /// <summary>Places a new order in <see cref="OrderStatus.Pending"/> and raises <see cref="OrderPlaced"/>.</summary>
    public static Order Place(OrderNumber number, CustomerId customerId, IReadOnlyCollection<OrderLine> lines, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0)
        {
            throw new DomainException("An order must contain at least one item.");
        }

        if (lines.Count > MaxItems)
        {
            throw new DomainException($"An order cannot contain more than {MaxItems} items.");
        }

        if (lines.DistinctBy(line => line.ProductCode).Count() != lines.Count)
        {
            throw new DomainException("A product can appear only once per order.");
        }

        now = Timestamp.Normalize(now);

        var order = new Order
        {
            Id = Guid.CreateVersion7(now),
            Number = number,
            CustomerId = customerId,
            Status = OrderStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };

        order._items.AddRange(lines.Select((line, index) => OrderItem.Create(order.Id, index + 1, line)));
        order.TotalAmount = Money.Normalize(order._items.Sum(item => item.Subtotal));
        order.Raise(new OrderPlaced(order.Id, number, customerId, order.TotalAmount, now));
        return order;
    }

    /// <summary>
    /// Cancels the order. Cancelling an already cancelled order succeeds without a new event, so a
    /// repeated request has no further effect.
    /// </summary>
    public Result Cancel(DateTimeOffset now)
    {
        if (Status == OrderStatus.Cancelled)
        {
            return Result.Success();
        }

        if (!IsCancellable)
        {
            return Result.Failure(OrderErrors.NotCancellable(Number, Status));
        }

        var previous = Status;
        MoveTo(OrderStatus.Cancelled, now);
        Raise(new OrderCancelled(Id, Number, CustomerId, previous, now));
        return Result.Success();
    }

    /// <summary>Confirms a pending order, which is what the asynchronous processing does.</summary>
    public Result Confirm(DateTimeOffset now)
    {
        if (Status != OrderStatus.Pending)
        {
            return Result.Failure(OrderErrors.InvalidTransition(Number, Status, OrderStatus.Confirmed));
        }

        MoveTo(OrderStatus.Confirmed, now);
        Raise(new OrderConfirmed(Id, Number, now));
        return Result.Success();
    }

    /// <summary>Hands a confirmed order over for delivery. No endpoint exposes it: fulfilment is outside the brief.</summary>
    public Result Ship(DateTimeOffset now) => Advance(OrderStatus.Confirmed, OrderStatus.Shipped, now);

    /// <summary>Marks a shipped order as delivered. No endpoint exposes it: fulfilment is outside the brief.</summary>
    public Result Deliver(DateTimeOffset now) => Advance(OrderStatus.Shipped, OrderStatus.Delivered, now);

    private Result Advance(OrderStatus from, OrderStatus to, DateTimeOffset now)
    {
        if (Status != from)
        {
            return Result.Failure(OrderErrors.InvalidTransition(Number, Status, to));
        }

        MoveTo(to, now);
        return Result.Success();
    }

    private void MoveTo(OrderStatus status, DateTimeOffset now)
    {
        Status = status;
        UpdatedAt = Timestamp.Normalize(now);
    }
}
