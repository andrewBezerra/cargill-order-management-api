using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Domain.UnitTests;

/// <summary>Edges of the rules, found by mutation testing: each test pins one boundary.</summary>
[Trait("Type", "UnitTests")]
public sealed class BoundaryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "An identifier of exactly the maximum length is valid")]
    public void Identifier_AtExactlyTheMaximumLength_IsValid() =>
        Identifier.IsValid(new string('A', Identifier.MaxLength)).ShouldBeTrue();

    [Fact(DisplayName = "Order lines are numbered in request order")]
    public void Order_NumbersItsLinesInRequestOrder()
    {
        var order = Order.Place(
            OrderNumber.FromSequence(10001),
            CustomerId.Create("CUST-1001"),
            [new OrderLine(ProductCode.Create("PROD-002"), 1, 1m), new OrderLine(ProductCode.Create("PROD-001"), 1, 1m)],
            Now);

        order.Items.Select(item => (item.LineNumber, item.ProductCode.Value)).ShouldBe([(1, "PROD-002"), (2, "PROD-001")]);
    }

    [Fact(DisplayName = "An order with exactly 50 items is allowed")]
    public void Order_WithExactlyTheMaximumItems_IsAllowed()
    {
        var lines = Enumerable.Range(1, Order.MaxItems).Select(i => new OrderLine(ProductCode.Create($"P-{i}"), 1, 1m)).ToList();

        Order.Place(OrderNumber.FromSequence(10001), CustomerId.Create("C"), lines, Now).Items.Count.ShouldBe(Order.MaxItems);
    }

    [Fact(DisplayName = "The maximum quantity of 1000 is allowed")]
    public void OrderItem_TheMaximumQuantity_IsAllowed() =>
        Order.Place(OrderNumber.FromSequence(10001), CustomerId.Create("C"), [new OrderLine(ProductCode.Create("P"), OrderItem.MaxQuantity, 1m)], Now)
            .TotalAmount.ShouldBe(1000.00m);

    [Fact(DisplayName = "The not-cancellable error names the order and its status")]
    public void NotCancellable_TellsTheConsumerTheOrderAndItsStatus() =>
        OrderErrors.NotCancellable(OrderNumber.FromSequence(10001), OrderStatus.Shipped).Message
            .ShouldBe("Order ORD-10001 is Shipped and can no longer be cancelled.");

    [Fact(DisplayName = "Null lines are a programming error")]
    public void Order_WithNullLines_IsAProgrammingError() =>
        Should.Throw<ArgumentNullException>(() => Order.Place(OrderNumber.FromSequence(10001), CustomerId.Create("C"), null!, Now));

    [Fact(DisplayName = "A free item is allowed")]
    public void OrderItem_AFreeItem_IsAllowed()
    {
        var order = Order.Place(OrderNumber.FromSequence(10001), CustomerId.Create("C"), [new OrderLine(ProductCode.Create("GIFT"), 1, 0m)], Now);

        order.TotalAmount.ShouldBe(0.00m);
    }

    [Fact(DisplayName = "A negative item price is rejected")]
    public void OrderItem_ANegativePrice_IsRejected() =>
        Should.Throw<DomainException>(() =>
            Order.Place(OrderNumber.FromSequence(10001), CustomerId.Create("C"), [new OrderLine(ProductCode.Create("P"), 1, -0.01m)], Now));

    [Fact(DisplayName = "A product without a name is rejected")]
    public void Product_WithoutAName_IsRejected() =>
        Should.Throw<DomainException>(() => Product.Create(Guid.CreateVersion7(), ProductCode.Create("P"), " ", 1m, 1));

    [Fact(DisplayName = "A product with a negative price is rejected")]
    public void Product_WithANegativePrice_IsRejected() =>
        Should.Throw<DomainException>(() => Product.Create(Guid.CreateVersion7(), ProductCode.Create("P"), "Name", -1m, 1));

    [Fact(DisplayName = "A free, out-of-stock product is allowed")]
    public void Product_FreeAndOutOfStock_IsAllowed()
    {
        var product = Product.Create(Guid.CreateVersion7(), ProductCode.Create("P"), "Name", 0m, 0);

        product.UnitPrice.ShouldBe(0.00m);
        product.HasStockFor(1).ShouldBeFalse();
    }

    [Fact(DisplayName = "Timestamps drop sub-microsecond ticks and convert to UTC")]
    public void Timestamp_Normalize_DropsSubMicrosecondTicksAndConvertsToUtc()
    {
        var instant = new DateTimeOffset(2026, 11, 27, 11, 0, 0, TimeSpan.FromHours(-3)).AddTicks(12_345_679);

        var normalized = Timestamp.Normalize(instant);

        normalized.Offset.ShouldBe(TimeSpan.Zero);
        normalized.UtcTicks.ShouldBe(instant.UtcTicks - 9);
        (normalized.UtcTicks % 10).ShouldBe(0);
    }

    [Fact(DisplayName = "A failure requires an error")]
    public void Result_Failure_RequiresAnError()
    {
        Should.Throw<ArgumentNullException>(() => Result.Failure(null!));
        Should.Throw<ArgumentNullException>(() => Result.Failure<int>(null!));
    }

    [Fact(DisplayName = "A success exposes its value")]
    public void Result_Success_ExposesItsValue()
    {
        Result<int> result = 42;

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(42);
    }

    [Fact(DisplayName = "Reading the value of a failure names the error code")]
    public void Result_ValueOfAFailure_NamesTheErrorCode()
    {
        var result = Result.Failure<int>(Error.Conflict("x.conflict", "Conflict."));

        Should.Throw<InvalidOperationException>(() => _ = result.Value).Message.ShouldContain("x.conflict");
    }

    [Fact(DisplayName = "A validation error with fields uses the request.invalid code")]
    public void Error_ValidationWithFields_UsesTheRequestInvalidCode()
    {
        var error = Error.Validation(new Dictionary<string, string[]> { ["items"] = ["Required."] });

        error.Code.ShouldBe("request.invalid");
        error.Message.ShouldNotBeNullOrWhiteSpace();
        error.Type.ShouldBe(ErrorType.Validation);
        error.Fields["items"].ShouldBe(["Required."]);
    }
}
