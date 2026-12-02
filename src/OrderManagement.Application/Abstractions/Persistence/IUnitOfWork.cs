namespace OrderManagement.Application.Abstractions.Persistence;

/// <summary>
/// Commit point of a command. A command calls <see cref="SaveChangesAsync"/> once: the aggregate changes, the
/// idempotency record and the outbox messages for the domain events are written in that single call, which the
/// database runs as one transaction.
/// </summary>
public interface IUnitOfWork
{
    /// <exception cref="ConcurrencyConflictException">Another transaction changed the same row first.</exception>
    /// <exception cref="UniqueConstraintViolationException">A unique constraint rejected the write.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
