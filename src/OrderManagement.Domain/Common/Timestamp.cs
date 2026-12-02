namespace OrderManagement.Domain.Common;

/// <summary>Time rules. Instants carry microsecond precision, the precision they are stored with.</summary>
public static class Timestamp
{
    private const long TicksPerMicrosecond = TimeSpan.TicksPerMillisecond / 1000;

    /// <summary>
    /// Drops the sub-microsecond ticks and converts to UTC, so an order returned right after it is placed is
    /// identical to the same order read back later.
    /// </summary>
    public static DateTimeOffset Normalize(DateTimeOffset instant) =>
        new(instant.UtcTicks - (instant.UtcTicks % TicksPerMicrosecond), TimeSpan.Zero);
}
