namespace OrderManagement.Infrastructure.Persistence;

/// <summary>Database settings, bound from the <c>Database</c> configuration section.</summary>
public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>
    /// How many times a save is retried after a transient failure (dropped connection, failover). Safe because every
    /// command is a single SaveChanges with no user-initiated transaction.
    /// </summary>
    public int MaxRetryCount { get; set; } = 3;
}
