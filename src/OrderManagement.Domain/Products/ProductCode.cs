using OrderManagement.Domain.Common;

namespace OrderManagement.Domain.Products;

/// <summary>Public identifier of a product, such as <c>PROD-001</c>.</summary>
public readonly record struct ProductCode
{
    private ProductCode(string value) => Value = value;

    public string Value { get; }

    public static ProductCode Create(string value) =>
        Identifier.IsValid(value)
            ? new ProductCode(value)
            : throw new DomainException($"'{value}' is not a valid product code.");

    public override string ToString() => Value;
}
