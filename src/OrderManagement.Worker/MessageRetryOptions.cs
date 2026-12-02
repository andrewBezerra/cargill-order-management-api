namespace OrderManagement.Worker;

/// <summary>
/// Retry schedule for messages that fail on a transient error, bound from the <c>Messaging:Retry</c> configuration
/// section. A message first retries in process after each <see cref="Cooldowns"/> delay, then is rescheduled after
/// each <see cref="Scheduled"/> delay, and finally goes to the dead-letter table.
/// </summary>
public sealed class MessageRetryOptions
{
    public const string Section = "Messaging:Retry";

    private static readonly TimeSpan[] DefaultCooldowns =
        [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2)];

    private static readonly TimeSpan[] DefaultScheduled =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)];

    // Null until configured: binding a list onto a pre-filled default appends to it instead of replacing it.
    public IReadOnlyList<TimeSpan>? Cooldowns { get; set; }

    public IReadOnlyList<TimeSpan>? Scheduled { get; set; }

    public TimeSpan[] EffectiveCooldowns => Effective(Cooldowns, DefaultCooldowns, nameof(Cooldowns));

    public TimeSpan[] EffectiveScheduled => Effective(Scheduled, DefaultScheduled, nameof(Scheduled));

    private static TimeSpan[] Effective(IReadOnlyList<TimeSpan>? configured, TimeSpan[] defaults, string name)
    {
        if (configured is null || configured.Count == 0)
        {
            return defaults;
        }

        return configured.All(delay => delay > TimeSpan.Zero)
            ? [.. configured]
            : throw new InvalidOperationException($"{Section}:{name} must contain only positive delays.");
    }
}
