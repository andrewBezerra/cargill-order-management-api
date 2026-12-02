using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Domain.UnitTests;

[Trait("Type", "UnitTests")]
public sealed class ValueObjectTests
{
    [Theory(DisplayName = "A customer id accepts letters, digits, dash and underscore")]
    [InlineData("CUST-1001")]
    [InlineData("a")]
    [InlineData("customer_42")]
    public void CustomerId_AcceptsLettersDigitsDashAndUnderscore(string value) =>
        CustomerId.Create(value).Value.ShouldBe(value);

    [Theory(DisplayName = "A customer id rejects anything else")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("-CUST")]
    [InlineData("CUST 1001")]
    [InlineData("CUST;DROP")]
    [InlineData("CUST-1001\n")]
    public void CustomerId_RejectsAnythingElse(string value) =>
        Should.Throw<DomainException>(() => CustomerId.Create(value));

    [Fact(DisplayName = "An identifier longer than 50 characters is rejected")]
    public void Identifier_RejectsValuesLongerThanTheLimit() =>
        Identifier.IsValid(new string('A', Identifier.MaxLength + 1)).ShouldBeFalse();

    [Fact(DisplayName = "An invalid product code is rejected")]
    public void ProductCode_RejectsAnInvalidCode() =>
        Should.Throw<DomainException>(() => ProductCode.Create("PROD 001"));

    [Fact(DisplayName = "An order number is formatted like ORD-10001")]
    public void OrderNumber_FromSequence_FormatsLikeTheContract() =>
        OrderNumber.FromSequence(10001).Value.ShouldBe("ORD-10001");

    [Fact(DisplayName = "A sequence value below 10001 is rejected")]
    public void OrderNumber_FromSequence_BelowTheFirstValue_IsRejected() =>
        Should.Throw<DomainException>(() => OrderNumber.FromSequence(1));

    [Theory(DisplayName = "Parsing accepts only the ORD- plus digits format")]
    [InlineData("ORD-10001", true)]
    [InlineData("ORD-123456789", true)]
    [InlineData("ORD-1", false)]
    [InlineData("ord-10001", false)]
    [InlineData("10001", false)]
    [InlineData("ORD-10001 ", false)]
    [InlineData("ORD-10001\n", false)]
    [InlineData(null, false)]
    public void OrderNumber_TryParse_AcceptsOnlyTheContractFormat(string? value, bool expected) =>
        OrderNumber.TryParse(value, out _).ShouldBe(expected);

    [Theory(DisplayName = "Money rounds to two places and keeps the scale")]
    [InlineData("150", "150.00")]
    [InlineData("0.125", "0.12")]
    [InlineData("0.135", "0.14")]
    [InlineData("99.999", "100.00")]
    public void Money_Normalize_RoundsToTwoPlacesAndKeepsTheScale(string input, string expected) =>
        Money.Normalize(decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture))
            .ToString(System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe(expected);

    [Fact(DisplayName = "Stock is checked against the available quantity")]
    public void Product_HasStockFor_ComparesWithTheAvailableQuantity()
    {
        var product = Product.Create(Guid.CreateVersion7(), ProductCode.Create("PROD-001"), "Widget", 50m, stockQuantity: 3);

        product.HasStockFor(3).ShouldBeTrue();
        product.HasStockFor(4).ShouldBeFalse();
    }

    [Fact(DisplayName = "A product with negative stock is rejected")]
    public void Product_WithNegativeStock_IsRejected() =>
        Should.Throw<DomainException>(() =>
            Product.Create(Guid.CreateVersion7(), ProductCode.Create("PROD-001"), "Widget", 1m, stockQuantity: -1));

    [Fact(DisplayName = "Reading the value of a failure throws")]
    public void Result_ValueOfAFailure_Throws()
    {
        Result<int> result = Error.NotFound("x.not_found", "Missing.");

        Should.Throw<InvalidOperationException>(() => _ = result.Value);
    }
}
