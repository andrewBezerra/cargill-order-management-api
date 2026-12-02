using OrderManagement.Domain.Common;

namespace OrderManagement.Domain.Customers;

/// <summary>
/// Identifier of the customer who owns an order, such as <c>CUST-1001</c>. Customers are managed
/// outside this service, so only the identifier is kept.
/// </summary>
public readonly record struct CustomerId
{
    private CustomerId(string value) => Value = value;

    public string Value { get; }

    public static CustomerId Create(string value) =>
        Identifier.IsValid(value)
            ? new CustomerId(value)
            : throw new DomainException($"'{value}' is not a valid customer id.");

    public override string ToString() => Value;
}
