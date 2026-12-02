using OrderManagement.Application.Orders.CreateOrder;
using OrderManagement.Application.Orders.ListOrders;

namespace OrderManagement.Application.UnitTests;

[Trait("Type", "UnitTests")]
public sealed class ValidatorTests
{
    private static readonly CreateOrderCommandValidator CreateValidator = new();
    private static readonly ListOrdersQueryValidator ListValidator = new();

    private static CreateOrderCommand Valid() =>
        new("CUST-1001", [new CreateOrderItem("PROD-001", 2), new CreateOrderItem("PROD-002", 1)], "key-1");

    [Fact(DisplayName = "The brief's example request is valid")]
    public void Create_TheContractExample_IsValid() => CreateValidator.Validate(Valid()).IsValid.ShouldBeTrue();

    [Fact(DisplayName = "An order without items is rejected")]
    public void Create_WithoutItems_IsInvalid()
    {
        var result = CreateValidator.Validate(Valid() with { Items = [] });

        result.Errors.ShouldHaveSingleItem().ErrorMessage.ShouldBe("An order must contain at least one item.");
    }

    [Fact(DisplayName = "A null items list is rejected without throwing")]
    public void Create_WithNullItems_IsInvalidWithoutThrowing() =>
        CreateValidator.Validate(Valid() with { Items = null! }).IsValid.ShouldBeFalse();

    [Fact(DisplayName = "A null item is rejected without throwing")]
    public void Create_WithANullItem_IsInvalidWithoutThrowing() =>
        CreateValidator.Validate(Valid() with { Items = [null!] }).IsValid.ShouldBeFalse();

    [Fact(DisplayName = "The same product twice is rejected")]
    public void Create_WithTheSameProductTwice_IsInvalid() =>
        CreateValidator.Validate(Valid() with { Items = [new("PROD-001", 1), new("PROD-001", 2)] })
            .Errors.ShouldContain(e => e.ErrorMessage.Contains("only once"));

    [Theory(DisplayName = "A quantity outside 1 to 1000 is rejected")]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(1001)]
    public void Create_WithAQuantityOutOfRange_IsInvalid(int quantity) =>
        CreateValidator.Validate(Valid() with { Items = [new("PROD-001", quantity)] }).IsValid.ShouldBeFalse();

    [Fact(DisplayName = "More than 50 items are rejected")]
    public void Create_WithTooManyItems_IsInvalid() =>
        CreateValidator.Validate(Valid() with { Items = [.. Enumerable.Range(1, 51).Select(i => new CreateOrderItem($"P-{i}", 1))] })
            .IsValid.ShouldBeFalse();

    [Theory(DisplayName = "An invalid customerId is rejected")]
    [InlineData("")]
    [InlineData("bad id")]
    [InlineData("<script>")]
    public void Create_WithAnInvalidCustomerId_IsInvalid(string customerId) =>
        CreateValidator.Validate(Valid() with { CustomerId = customerId }).IsValid.ShouldBeFalse();

    [Theory(DisplayName = "An invalid Idempotency-Key is rejected")]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("acentuação")]
    public void Create_WithAnInvalidIdempotencyKey_IsInvalid(string key) =>
        CreateValidator.Validate(Valid() with { IdempotencyKey = key })
            .Errors.ShouldContain(e => e.PropertyName == "IdempotencyKey");

    [Fact(DisplayName = "An Idempotency-Key over 100 characters is rejected")]
    public void Create_WithATooLongIdempotencyKey_IsInvalid() =>
        CreateValidator.Validate(Valid() with { IdempotencyKey = new string('k', 101) }).IsValid.ShouldBeFalse();

    [Theory(DisplayName = "Paging accepts page from 1 and pageSize from 1 to 100")]
    [InlineData("CUST-1001", 1, 20, true)]
    [InlineData("CUST-1001", 1, 100, true)]
    [InlineData("CUST-1001", 0, 20, false)]
    [InlineData("CUST-1001", 1, 0, false)]
    [InlineData("CUST-1001", 1, 101, false)]
    [InlineData("", 1, 20, false)]
    public void List_PagingRules(string customerId, int page, int pageSize, bool valid) =>
        ListValidator.Validate(new ListOrdersQuery(customerId, page, pageSize)).IsValid.ShouldBe(valid);
}
