using OrderManagement.Application.Orders;
using OrderManagement.Domain.Customers;

namespace OrderManagement.Application.Abstractions.Persistence;

/// <summary>
/// The first successful outcome of an <c>Idempotency-Key</c>. A repeated request with the same key and body
/// gets <see cref="Response"/> back instead of creating another order.
/// </summary>
public sealed class IdempotencyRecord
{
    /// <summary>
    /// Name of the database key on (customer, key). When two requests with the same key race, this constraint
    /// rejects the second one.
    /// </summary>
    public const string KeyConstraintName = "pk_idempotency_keys";

    /// <summary>Longest accepted <c>Idempotency-Key</c>.</summary>
    public const int MaxKeyLength = 100;

    private IdempotencyRecord()
    {
    }

    public CustomerId CustomerId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the canonical request body, to detect a key reused with a different body.</summary>
    public string RequestHash { get; private set; } = string.Empty;

    public OrderResponse Response { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public static IdempotencyRecord Create(
        CustomerId customerId, string key, string requestHash, OrderResponse response, DateTimeOffset now, TimeSpan lifetime) =>
        new()
        {
            CustomerId = customerId,
            Key = key,
            RequestHash = requestHash,
            Response = response,
            CreatedAt = now,
            ExpiresAt = now + lifetime,
        };

    /// <summary>
    /// Reuses an expired key for a new request. Updating the row in place keeps the whole command in a single
    /// save, instead of a delete followed by an insert of the same key.
    /// </summary>
    public void Renew(string requestHash, OrderResponse response, DateTimeOffset now, TimeSpan lifetime)
    {
        RequestHash = requestHash;
        Response = response;
        CreatedAt = now;
        ExpiresAt = now + lifetime;
    }
}
