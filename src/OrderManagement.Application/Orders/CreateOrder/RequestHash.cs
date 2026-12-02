using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OrderManagement.Application.Orders.CreateOrder;

/// <summary>Fingerprint of a create-order request, to tell a true retry from a key reused for another body.</summary>
internal static class RequestHash
{
    /// <summary>SHA-256 over a canonical JSON of the fields that define the order, as lowercase hex.</summary>
    public static string Compute(CreateOrderCommand command)
    {
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            c = command.CustomerId,
            i = command.Items.Select(item => new { p = item.ProductId, q = item.Quantity }),
        });
        return Convert.ToHexStringLower(SHA256.HashData(canonical));
    }

    public static bool Matches(string storedHash, string hash) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(storedHash), Encoding.ASCII.GetBytes(hash));
}
