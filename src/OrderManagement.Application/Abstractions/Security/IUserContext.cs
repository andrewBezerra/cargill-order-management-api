using OrderManagement.Domain.Customers;

namespace OrderManagement.Application.Abstractions.Security;

/// <summary>Who is calling. Filled from the access token at the edge.</summary>
public interface IUserContext
{
    /// <summary>The customer the caller acts as. Null for callers that are not customers.</summary>
    string? CustomerId { get; }

    /// <summary>Administrators can read and cancel any customer's orders.</summary>
    bool IsAdmin { get; }
}

public static class UserContextExtensions
{
    /// <summary>Owner-or-admin rule: a customer only reaches their own orders (prevents IDOR).</summary>
    public static bool CanAccess(this IUserContext user, CustomerId owner)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsAdmin || string.Equals(user.CustomerId, owner.Value, StringComparison.Ordinal);
    }

    public static bool CanAccess(this IUserContext user, string ownerCustomerId)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsAdmin || string.Equals(user.CustomerId, ownerCustomerId, StringComparison.Ordinal);
    }
}
