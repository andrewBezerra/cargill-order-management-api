using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.IntegrationEvents;
using OrderManagement.Domain.Common;
using Wolverine.EntityFrameworkCore;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
/// Saves the tracked changes together with the integration events of the changed aggregates (transactional
/// outbox), and turns database errors into the application's persistence exceptions.
/// </summary>
internal sealed class UnitOfWork(IDbContextOutbox<OrderManagementDbContext> outbox) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var aggregates = outbox.DbContext.ChangeTracker
            .Entries<AggregateRoot>()
            .Select(entry => entry.Entity)
            .Where(aggregate => aggregate.DomainEvents.Count > 0)
            .ToList();

        // With the envelope tables mapped in the DbContext, publishing only adds an outbox row to the change
        // tracker: it is written by the SaveChanges below, in the same transaction as the order.
        foreach (var domainEvent in aggregates.SelectMany(aggregate => aggregate.DomainEvents))
        {
            switch (IntegrationEventMapper.Map(domainEvent))
            {
                case OrderPlacedIntegrationEvent placed:
                    await outbox.PublishAsync(placed);
                    break;
                case OrderCancelledIntegrationEvent cancelled:
                    await outbox.PublishAsync(cancelled);
                    break;
                default:
                    break;
            }
        }

        try
        {
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("The row was changed by another transaction.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw new UniqueConstraintViolationException(pg.ConstraintName ?? string.Empty, "A unique constraint rejected the write.", e);
        }

        aggregates.ForEach(aggregate => aggregate.ClearDomainEvents());
    }
}
