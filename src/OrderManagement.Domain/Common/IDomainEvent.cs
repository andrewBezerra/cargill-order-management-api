namespace OrderManagement.Domain.Common;

/// <summary>Something meaningful that happened inside an aggregate.</summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
