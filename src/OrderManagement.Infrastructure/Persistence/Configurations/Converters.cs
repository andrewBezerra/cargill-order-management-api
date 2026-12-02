using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

/// <summary>Value object to column conversions. Values read back were valid when written, so they are trusted.</summary>
internal static class Converters
{
    public static readonly ValueConverter<CustomerId, string> CustomerId = new(v => v.Value, v => Domain.Customers.CustomerId.Create(v));

    public static readonly ValueConverter<ProductCode, string> ProductCode = new(v => v.Value, v => Domain.Products.ProductCode.Create(v));

    public static readonly ValueConverter<OrderNumber, string> OrderNumber = new(v => v.Value, v => Parse(v));

    private static OrderNumber Parse(string value) =>
        Domain.Orders.OrderNumber.TryParse(value, out var number)
            ? number
            : throw new InvalidOperationException($"Stored order number '{value}' is malformed.");
}
