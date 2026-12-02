using Microsoft.Extensions.Time.Testing;
using OrderManagement.Application.Orders.CancelOrder;
using OrderManagement.Application.Orders.ConfirmOrder;
using OrderManagement.Application.Orders.GetOrder;
using OrderManagement.Application.Orders.ListOrders;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Application.UnitTests;

[Trait("Type", "UnitTests")]
public sealed class OrderLifecycleHandlerTests
{
    private const string Owner = "CUST-1001";

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 14, 0, 0, TimeSpan.Zero));
    private readonly InMemoryOrders _orders = new();
    private readonly RecordingUnitOfWork _unitOfWork = new();

    private Order AddOrder(string customer = Owner, long sequence = 10001)
    {
        var order = Order.Place(
            OrderNumber.FromSequence(sequence),
            CustomerId.Create(customer),
            [new OrderLine(ProductCode.Create("PROD-001"), 1, 10m)],
            _clock.GetUtcNow());
        order.ClearDomainEvents();
        _orders.Add(order);
        return order;
    }

    private CancelOrderCommandHandler Cancel(string? customerId = Owner, bool isAdmin = false) =>
        new(new FakeUser(customerId, isAdmin), _orders, _unitOfWork, _clock);

    [Fact(DisplayName = "Cancelling a pending order cancels it and saves")]
    public async Task Cancel_APendingOrder_CancelsAndSaves()
    {
        var order = AddOrder();

        var result = await Cancel().HandleAsync(new CancelOrderCommand(order.Number.Value), CancellationToken.None);

        result.Value.Status.ShouldBe(OrderStatus.Cancelled);
        _unitOfWork.SaveCount.ShouldBe(1);
    }

    [Fact(DisplayName = "Cancelling an already cancelled order returns it again")]
    public async Task Cancel_AnAlreadyCancelledOrder_ReturnsItAgain()
    {
        var order = AddOrder();
        await Cancel().HandleAsync(new CancelOrderCommand(order.Number.Value), CancellationToken.None);

        var again = await Cancel().HandleAsync(new CancelOrderCommand(order.Number.Value), CancellationToken.None);

        again.IsSuccess.ShouldBeTrue();
        again.Value.Status.ShouldBe(OrderStatus.Cancelled);
    }

    [Fact(DisplayName = "Cancelling a shipped order is a conflict")]
    public async Task Cancel_AShippedOrder_IsAConflict()
    {
        var order = AddOrder();
        order.Confirm(_clock.GetUtcNow());
        order.Ship(_clock.GetUtcNow());

        var result = await Cancel().HandleAsync(new CancelOrderCommand(order.Number.Value), CancellationToken.None);

        result.Error!.Code.ShouldBe("order.not_cancellable");
        _unitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact(DisplayName = "Another customer's order looks like it does not exist")]
    public async Task Cancel_AnotherCustomersOrder_LooksLikeItDoesNotExist()
    {
        var order = AddOrder(customer: "CUST-2002");

        var result = await Cancel().HandleAsync(new CancelOrderCommand(order.Number.Value), CancellationToken.None);

        result.Error!.Code.ShouldBe("order.not_found");
        order.Status.ShouldBe(OrderStatus.Pending);
    }

    [Fact(DisplayName = "An administrator can cancel any order")]
    public async Task Cancel_AsAdministrator_WorksOnAnyOrder()
    {
        var order = AddOrder(customer: "CUST-2002");

        var result = await Cancel(customerId: null, isAdmin: true).HandleAsync(new CancelOrderCommand(order.Number.Value), CancellationToken.None);

        result.Value.Status.ShouldBe(OrderStatus.Cancelled);
    }

    [Theory(DisplayName = "Cancelling an unknown or malformed id is not found")]
    [InlineData("ORD-99999")]
    [InlineData("not-an-order")]
    public async Task Cancel_AnUnknownOrMalformedId_IsNotFound(string id) =>
        (await Cancel().HandleAsync(new CancelOrderCommand(id), CancellationToken.None)).Error!.Code.ShouldBe("order.not_found");

    [Fact(DisplayName = "Confirming a pending order confirms it")]
    public async Task Confirm_APendingOrder_Confirms()
    {
        var order = AddOrder();

        var result = await new ConfirmOrderCommandHandler(_orders, _unitOfWork, _clock)
            .HandleAsync(new ConfirmOrderCommand(order.Id), CancellationToken.None);

        result.Value.ShouldBe(ConfirmOrderOutcome.Confirmed);
        order.Status.ShouldBe(OrderStatus.Confirmed);
        _unitOfWork.SaveCount.ShouldBe(1);
    }

    [Fact(DisplayName = "Confirming a cancelled order is skipped without saving")]
    public async Task Confirm_ACancelledOrder_IsSkippedWithoutSaving()
    {
        var order = AddOrder();
        order.Cancel(_clock.GetUtcNow());

        var result = await new ConfirmOrderCommandHandler(_orders, _unitOfWork, _clock)
            .HandleAsync(new ConfirmOrderCommand(order.Id), CancellationToken.None);

        result.Value.ShouldBe(ConfirmOrderOutcome.Skipped);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        _unitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact(DisplayName = "Confirming an unknown order is not found")]
    public async Task Confirm_AnUnknownOrder_IsNotFound() =>
        (await new ConfirmOrderCommandHandler(_orders, _unitOfWork, _clock)
            .HandleAsync(new ConfirmOrderCommand(Guid.CreateVersion7()), CancellationToken.None))
        .Error!.Code.ShouldBe("order.not_found");

    [Fact(DisplayName = "Getting one's own order returns it")]
    public async Task Get_OwnOrder_ReturnsIt()
    {
        var order = AddOrder();

        var result = await new GetOrderQueryHandler(new FakeUser(Owner), _orders)
            .HandleAsync(new GetOrderQuery(order.Number.Value), CancellationToken.None);

        result.Value.Id.ShouldBe(order.Number.Value);
    }

    [Fact(DisplayName = "Getting another customer's order is not found")]
    public async Task Get_AnotherCustomersOrder_IsNotFound()
    {
        var order = AddOrder(customer: "CUST-2002");

        var result = await new GetOrderQueryHandler(new FakeUser(Owner), _orders)
            .HandleAsync(new GetOrderQuery(order.Number.Value), CancellationToken.None);

        result.Error!.Type.ShouldBe(ErrorType.NotFound);
    }

    [Fact(DisplayName = "Listing another customer's orders is forbidden")]
    public async Task List_AnotherCustomer_IsForbidden()
    {
        var result = await new ListOrdersQueryHandler(new FakeUser(Owner), _orders)
            .HandleAsync(new ListOrdersQuery("CUST-2002", 1, 20), CancellationToken.None);

        result.Error!.Code.ShouldBe("order.list_forbidden");
        result.Error.Type.ShouldBe(ErrorType.Forbidden);
    }

    [Fact(DisplayName = "Listing one's own orders returns the requested page")]
    public async Task List_OwnOrders_ReturnsTheRequestedPage()
    {
        for (var i = 0; i < 5; i++)
        {
            AddOrder(sequence: 10001 + i);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        var result = await new ListOrdersQueryHandler(new FakeUser(Owner), _orders)
            .HandleAsync(new ListOrdersQuery(Owner, Page: 2, PageSize: 2), CancellationToken.None);

        result.Value.TotalCount.ShouldBe(5);
        result.Value.TotalPages.ShouldBe(3);
        result.Value.Items.Select(o => o.Id).ShouldBe(["ORD-10003", "ORD-10002"]);
    }
}
