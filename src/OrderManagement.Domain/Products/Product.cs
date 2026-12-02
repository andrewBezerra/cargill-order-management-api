using OrderManagement.Domain.Common;

namespace OrderManagement.Domain.Products;

/// <summary>
/// A catalog product. The catalog is maintained outside this service: orders read the price and check
/// the stock, but never change them (see the assumptions document).
/// </summary>
public sealed class Product
{
    private Product()
    {
    }

    public Guid Id { get; private set; }

    public ProductCode Code { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public decimal UnitPrice { get; private set; }

    public int StockQuantity { get; private set; }

    public bool IsActive { get; private set; }

    public static Product Create(Guid id, ProductCode code, string name, decimal unitPrice, int stockQuantity, bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("A product needs a name.");
        }

        if (unitPrice < 0)
        {
            throw new DomainException("A product price cannot be negative.");
        }

        if (stockQuantity < 0)
        {
            throw new DomainException("Stock cannot be negative.");
        }

        return new Product
        {
            Id = id,
            Code = code,
            Name = name,
            UnitPrice = Money.Normalize(unitPrice),
            StockQuantity = stockQuantity,
            IsActive = isActive,
        };
    }

    public bool HasStockFor(int quantity) => quantity <= StockQuantity;
}
