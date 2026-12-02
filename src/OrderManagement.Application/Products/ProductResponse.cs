namespace OrderManagement.Application.Products;

/// <summary>A catalog product, as listed for building orders.</summary>
/// <param name="Id">Product code, such as <c>PROD-001</c>.</param>
/// <param name="Name">Display name.</param>
/// <param name="UnitPrice">Current price.</param>
/// <param name="StockQuantity">Units available.</param>
/// <param name="IsActive">Inactive products cannot be ordered.</param>
public sealed record ProductResponse(string Id, string Name, decimal UnitPrice, int StockQuantity, bool IsActive);
