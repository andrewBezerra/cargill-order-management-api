using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Domain.UnitTests;

[Trait("Type", "UnitTests")]
public sealed class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);
    private static readonly OrderNumber Number = OrderNumber.FromSequence(10001);
    private static readonly CustomerId Customer = CustomerId.Create("CUST-1001");

    private static OrderLine Line(string code, int quantity, decimal price) => new(ProductCode.Create(code), quantity, price);

    private static Order PlaceExampleOrder() =>
        Order.Place(Number, Customer, [Line("PROD-001", 2, 50.00m), Line("PROD-002", 1, 50.00m)], Now);

    [Fact(DisplayName = "The brief's example yields subtotals 100.00 and 50.00 and total 150.00")]
    public void Place_WithTheContractExample_CalculatesSubtotalsAndTotal()
    {
        var order = PlaceExampleOrder();

        order.Status.ShouldBe(OrderStatus.Pending);
        order.TotalAmount.ShouldBe(150.00m);
        order.Items.Select(i => i.Subtotal).ShouldBe([100.00m, 50.00m]);
        order.CreatedAt.ShouldBe(Now);
    }

    [Fact(DisplayName = "Amounts keep two decimal places, as in the contract")]
    public void Place_AmountsKeepTwoDecimalPlaces_SoTheySerializeLikeTheContract()
    {
        var order = Order.Place(Number, Customer, [Line("PROD-001", 3, 50m)], Now);

        order.TotalAmount.ToString(System.Globalization.CultureInfo.InvariantCulture).ShouldBe("150.00");
        order.Items[0].UnitPrice.ToString(System.Globalization.CultureInfo.InvariantCulture).ShouldBe("50.00");
    }

    [Fact(DisplayName = "Placing an order raises OrderPlaced with the total")]
    public void Place_RaisesOrderPlaced_WithTheTotal()
    {
        var order = PlaceExampleOrder();

        var placed = order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderPlaced>();
        placed.OrderNumber.ShouldBe(Number);
        placed.TotalAmount.ShouldBe(150.00m);
    }

    [Fact(DisplayName = "An order without items is rejected")]
    public void Place_WithoutItems_IsRejected() =>
        Should.Throw<DomainException>(() => Order.Place(Number, Customer, [], Now));

    [Fact(DisplayName = "The same product twice in one order is rejected")]
    public void Place_WithTheSameProductTwice_IsRejected() =>
        Should.Throw<DomainException>(() =>
            Order.Place(Number, Customer, [Line("PROD-001", 1, 10m), Line("PROD-001", 2, 10m)], Now));

    [Theory(DisplayName = "A quantity outside 1 to 1000 is rejected")]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(OrderItem.MaxQuantity + 1)]
    public void Place_WithQuantityOutOfRange_IsRejected(int quantity) =>
        Should.Throw<DomainException>(() => Order.Place(Number, Customer, [Line("PROD-001", quantity, 10m)], Now));

    [Fact(DisplayName = "An order with more than 50 items is rejected")]
    public void Place_WithMoreThanTheMaximumItems_IsRejected()
    {
        var lines = Enumerable.Range(1, Order.MaxItems + 1).Select(i => Line($"PROD-{i:000}", 1, 1m)).ToList();

        Should.Throw<DomainException>(() => Order.Place(Number, Customer, lines, Now));
    }

    [Theory(DisplayName = "Cancelling a pending or confirmed order raises OrderCancelled")]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Confirmed)]
    public void Cancel_FromACancellableStatus_CancelsAndRaisesOrderCancelled(OrderStatus status)
    {
        var order = OrderIn(status);
        var later = Now.AddMinutes(5);

        var result = order.Cancel(later);

        result.IsSuccess.ShouldBeTrue();
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.UpdatedAt.ShouldBe(later);
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderCancelled>().PreviousStatus.ShouldBe(status);
    }

    [Fact(DisplayName = "Cancelling a cancelled order succeeds without a new event")]
    public void Cancel_AnAlreadyCancelledOrder_SucceedsWithoutANewEvent()
    {
        var order = OrderIn(OrderStatus.Cancelled);

        var result = order.Cancel(Now.AddMinutes(10));

        result.IsSuccess.ShouldBeTrue();
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Cancelling after shipping fails with order.not_cancellable")]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void Cancel_AfterShipping_FailsWithNotCancellable(OrderStatus status)
    {
        var order = OrderIn(status);

        var result = order.Cancel(Now.AddMinutes(10));

        result.IsSuccess.ShouldBeFalse();
        result.Error.Code.ShouldBe("order.not_cancellable");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        order.Status.ShouldBe(status);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Confirming a pending order raises OrderConfirmed")]
    public void Confirm_APendingOrder_ConfirmsAndRaisesOrderConfirmed()
    {
        var order = OrderIn(OrderStatus.Pending);

        order.Confirm(Now.AddSeconds(1)).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.Confirmed);
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderConfirmed>();
    }

    [Theory(DisplayName = "Confirming an order that is not pending fails and keeps its status")]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    public void Confirm_AnOrderThatIsNotPending_FailsAndKeepsTheStatus(OrderStatus status)
    {
        var order = OrderIn(status);

        var result = order.Confirm(Now.AddSeconds(1));

        result.IsSuccess.ShouldBeFalse();
        result.Error.Code.ShouldBe("order.invalid_transition");
        order.Status.ShouldBe(status);
    }

    [Fact(DisplayName = "Shipping requires a confirmed order")]
    public void Ship_RequiresAConfirmedOrder() =>
        OrderIn(OrderStatus.Pending).Ship(Now).IsSuccess.ShouldBeFalse();

    [Fact(DisplayName = "Delivering requires a shipped order")]
    public void Deliver_RequiresAShippedOrder() =>
        OrderIn(OrderStatus.Confirmed).Deliver(Now).IsSuccess.ShouldBeFalse();

    /// <summary>Builds an order in the given status through the public transitions only, with no events left.</summary>
    private static Order OrderIn(OrderStatus status)
    {
        var order = PlaceExampleOrder();
        switch (status)
        {
            case OrderStatus.Confirmed:
                order.Confirm(Now);
                break;
            case OrderStatus.Shipped:
                order.Confirm(Now);
                order.Ship(Now);
                break;
            case OrderStatus.Delivered:
                order.Confirm(Now);
                order.Ship(Now);
                order.Deliver(Now);
                break;
            case OrderStatus.Cancelled:
                order.Cancel(Now);
                break;
            case OrderStatus.Pending:
            default:
                break;
        }

        order.Status.ShouldBe(status);
        order.ClearDomainEvents();
        return order;
    }
}
