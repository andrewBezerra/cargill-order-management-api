using OrderManagement.Domain.Common;
using OrderManagement.Domain.Products;

namespace OrderManagement.Domain.Orders;

/// <summary>
/// A line of an order. The unit price is a snapshot taken when the order is placed, so later catalog
/// price changes do not alter existing orders.
/// </summary>
public sealed class OrderItem
{
    public const int MinQuantity = 1;
    public const int MaxQuantity = 1000;

    private OrderItem()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    /// <summary>1-based position in the order, so items are always listed in the order they were requested.</summary>
    public int LineNumber { get; private set; }

    public ProductCode ProductCode { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Subtotal { get; private set; }

    internal static OrderItem Create(Guid orderId, int lineNumber, OrderLine line)
    {
        if (line.Quantity is < MinQuantity or > MaxQuantity)
        {
            throw new DomainException($"Quantity must be between {MinQuantity} and {MaxQuantity}.");
        }

        if (line.UnitPrice < 0)
        {
            throw new DomainException("Unit price cannot be negative.");
        }

        var unitPrice = Money.Normalize(line.UnitPrice);
        return new OrderItem
        {
            Id = Guid.CreateVersion7(),
            OrderId = orderId,
            LineNumber = lineNumber,
            ProductCode = line.ProductCode,
            Quantity = line.Quantity,
            UnitPrice = unitPrice,
            Subtotal = Money.Normalize(unitPrice * line.Quantity),
        };
    }
}

/// <summary>What is needed to place one line: the product, how many, and the catalog price at this moment.</summary>
public sealed record OrderLine(ProductCode ProductCode, int Quantity, decimal UnitPrice);
