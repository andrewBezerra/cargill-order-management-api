namespace OrderManagement.Application.Abstractions.Persistence;

/// <summary>How long idempotency keys are kept, bound from the <c>Idempotency</c> configuration section.</summary>
public sealed class IdempotencyOptions
{
    public const string Section = "Idempotency";

    /// <summary>
    /// How long a key protects against duplicates. A repeat within this time is replayed; after it, the same key
    /// places a new order. Part of the API contract (see docs/api.md), so change it knowingly.
    /// </summary>
    public TimeSpan KeyLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>How often the worker deletes expired keys. Expired keys are ignored meanwhile, so this only bounds table growth.</summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromMinutes(15);

    public bool IsValid() => KeyLifetime > TimeSpan.Zero && CleanupInterval > TimeSpan.Zero;
}
