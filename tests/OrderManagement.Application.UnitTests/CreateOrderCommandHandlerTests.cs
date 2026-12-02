using Microsoft.Extensions.Time.Testing;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Orders.CreateOrder;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.UnitTests;

[Trait("Type", "UnitTests")]
public sealed class CreateOrderCommandHandlerTests
{
    private const string Customer = "CUST-1001";
    private const string Key = "8f1c1b6e-5d3a-4f7e-9a51-0c2b8e4d7a10";

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 14, 0, 0, TimeSpan.Zero));
    private readonly InMemoryOrders _orders = new();
    private readonly InMemoryIdempotency _idempotency = new();
    private readonly RecordingUnitOfWork _unitOfWork = new();

    // Not the 24-hour default, so the tests prove the configured lifetime is the one applied.
    private readonly IdempotencyOptions _idempotencyOptions = new() { KeyLifetime = TimeSpan.FromHours(2) };
    private readonly InMemoryProducts _products = new InMemoryProducts()
        .With("PROD-001", 50.00m, stock: 10)
        .With("PROD-002", 50.00m, stock: 1)
        .With("PROD-003", 20.00m, stock: 5, active: false);

    private CreateOrderCommandHandler Handler(string? customerId = Customer, bool isAdmin = false) =>
        new(new FakeUser(customerId, isAdmin), _idempotency, _products, new SequenceNumbers(), _orders, _unitOfWork, _idempotencyOptions, _clock);

    private static CreateOrderCommand ExampleCommand(string key = Key, string customer = Customer) =>
        new(customer, [new CreateOrderItem("PROD-001", 2), new CreateOrderItem("PROD-002", 1)], key);

    [Fact(DisplayName = "The brief's example places a pending order priced by the server")]
    public async Task Handle_TheContractExample_PlacesAPendingOrderPricedByTheServer()
    {
        var result = await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var order = result.Value.Order;
        order.Id.ShouldBe("ORD-10001");
        order.CustomerId.ShouldBe(Customer);
        order.Status.ShouldBe(OrderStatus.Pending);
        order.TotalAmount.ShouldBe(150.00m);
        order.CreatedAt.ShouldBe(_clock.GetUtcNow());
        order.Items.Select(i => (i.ProductId, i.Quantity, i.UnitPrice, i.Subtotal))
            .ShouldBe([("PROD-001", 2, 50.00m, 100.00m), ("PROD-002", 1, 50.00m, 50.00m)]);
        result.Value.Replayed.ShouldBeFalse();
    }

    [Fact(DisplayName = "The order and its idempotency record are written in one save")]
    public async Task Handle_WritesTheOrderAndTheIdempotencyRecordInOneSave()
    {
        await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);

        _orders.Items.ShouldHaveSingleItem();
        _idempotency.Items.ShouldHaveSingleItem().Key.ShouldBe(Key);
        _unitOfWork.SaveCount.ShouldBe(1);
    }

    [Fact(DisplayName = "Placing an order for another customer is forbidden and writes nothing")]
    public async Task Handle_ForAnotherCustomer_IsForbiddenAndWritesNothing()
    {
        var result = await Handler(customerId: "CUST-9999").HandleAsync(ExampleCommand(), CancellationToken.None);

        result.Error!.Code.ShouldBe("order.customer_mismatch");
        result.Error.Type.ShouldBe(ErrorType.Forbidden);
        _orders.Items.ShouldBeEmpty();
        _unitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact(DisplayName = "An administrator can place an order for any customer")]
    public async Task Handle_AnAdministrator_CanPlaceAnOrderForAnyCustomer()
    {
        var result = await Handler(customerId: null, isAdmin: true).HandleAsync(ExampleCommand(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact(DisplayName = "The same key and body replay the first response without a new order")]
    public async Task Handle_TheSameKeyAndBodyAgain_ReplaysTheFirstResponseWithoutANewOrder()
    {
        var first = await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);
        _orders.Items[0].Confirm(_clock.GetUtcNow());

        var second = await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);

        second.Value.Replayed.ShouldBeTrue();
        second.Value.Order.ShouldBe(first.Value.Order);
        second.Value.Order.Status.ShouldBe(OrderStatus.Pending, "a replay returns the original response, not the current state");
        _orders.Items.ShouldHaveSingleItem();
        _unitOfWork.SaveCount.ShouldBe(1);
    }

    [Fact(DisplayName = "The same key with a different body is rejected")]
    public async Task Handle_TheSameKeyWithADifferentBody_IsRejected()
    {
        await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);
        var different = new CreateOrderCommand(Customer, [new CreateOrderItem("PROD-001", 3)], Key);

        var result = await Handler().HandleAsync(different, CancellationToken.None);

        result.Error!.Code.ShouldBe("idempotency.key_reused");
        result.Error.Type.ShouldBe(ErrorType.Unprocessable);
        _orders.Items.ShouldHaveSingleItem();
    }

    [Fact(DisplayName = "The same key from another customer is an independent request")]
    public async Task Handle_TheSameKeyFromAnotherCustomer_IsAnIndependentRequest()
    {
        await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);

        var result = await Handler(customerId: "CUST-2002").HandleAsync(ExampleCommand(customer: "CUST-2002"), CancellationToken.None);

        result.Value.Replayed.ShouldBeFalse();
        _orders.Items.Count.ShouldBe(2);
    }

    [Fact(DisplayName = "An expired Idempotency-Key places a new order and renews the record")]
    public async Task Handle_AnExpiredKey_PlacesANewOrderAndRenewsTheRecord()
    {
        await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);
        _clock.Advance(_idempotencyOptions.KeyLifetime);

        var result = await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);

        result.Value.Replayed.ShouldBeFalse();
        _orders.Items.Count.ShouldBe(2);
        var record = _idempotency.Items.ShouldHaveSingleItem();
        record.Response.Id.ShouldBe(result.Value.Order.Id);
        record.ExpiresAt.ShouldBe(_clock.GetUtcNow() + _idempotencyOptions.KeyLifetime);
    }

    [Fact(DisplayName = "All unknown products are reported in one error")]
    public async Task Handle_UnknownProducts_AreAllReportedTogether()
    {
        var command = new CreateOrderCommand(Customer, [new CreateOrderItem("PROD-404", 1), new CreateOrderItem("PROD-405", 1)], Key);

        var result = await Handler().HandleAsync(command, CancellationToken.None);

        result.Error!.Code.ShouldBe("product.not_found");
        result.Error.Type.ShouldBe(ErrorType.Unprocessable);
        result.Error.Message.ShouldContain("PROD-404");
        result.Error.Message.ShouldContain("PROD-405");
        _unitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact(DisplayName = "An inactive product is reported as unavailable")]
    public async Task Handle_AnInactiveProduct_IsUnavailable()
    {
        var command = new CreateOrderCommand(Customer, [new CreateOrderItem("PROD-003", 1)], Key);

        var result = await Handler().HandleAsync(command, CancellationToken.None);

        result.Error!.Code.ShouldBe("product.unavailable");
    }

    [Fact(DisplayName = "Ordering more than the stock is a conflict and writes nothing")]
    public async Task Handle_MoreThanTheStock_IsAConflictAndWritesNothing()
    {
        var command = new CreateOrderCommand(Customer, [new CreateOrderItem("PROD-002", 2)], Key);

        var result = await Handler().HandleAsync(command, CancellationToken.None);

        result.Error!.Code.ShouldBe("stock.insufficient");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        _idempotency.Items.ShouldBeEmpty("a failed request does not consume the key, so a retry is evaluated again");
        _unitOfWork.SaveCount.ShouldBe(0);
    }

    [Fact(DisplayName = "Ordering exactly the available stock is accepted")]
    public async Task Handle_ExactlyTheAvailableStock_IsAccepted()
    {
        var command = new CreateOrderCommand(Customer, [new CreateOrderItem("PROD-002", 1)], Key);

        (await Handler().HandleAsync(command, CancellationToken.None)).IsSuccess.ShouldBeTrue();
    }

    [Fact(DisplayName = "Losing the race to a concurrent request with the same key returns a conflict")]
    public async Task Handle_WhenAConcurrentRequestWithTheSameKeyWins_ReturnsAConflict()
    {
        _unitOfWork.FailNextSaveWith = new UniqueConstraintViolationException(
            IdempotencyRecord.KeyConstraintName, "duplicate key", new InvalidOperationException());

        var result = await Handler().HandleAsync(ExampleCommand(), CancellationToken.None);

        result.Error!.Code.ShouldBe("idempotency.concurrent_request");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
    }

    [Fact(DisplayName = "A unique violation other than the idempotency key is not swallowed")]
    public async Task Handle_AnotherUniqueViolation_IsNotSwallowed()
    {
        _unitOfWork.FailNextSaveWith = new UniqueConstraintViolationException("some_other_key", "duplicate key", new InvalidOperationException());

        await Should.ThrowAsync<UniqueConstraintViolationException>(() => Handler().HandleAsync(ExampleCommand(), CancellationToken.None));
    }
}
