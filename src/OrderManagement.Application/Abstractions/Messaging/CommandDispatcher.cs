using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Abstractions.Messaging;

/// <summary>
/// Runs each command attempt in its own DI scope and retries on optimistic concurrency conflicts.
/// </summary>
/// <remarks>
/// A conflict means another transaction changed the row after it was read. Retrying re-reads the current state
/// and re-applies the business rule, so two simultaneous cancellations both succeed (cancelling is idempotent),
/// and a cancellation racing the worker's confirmation is decided by the rule, not by timing. Each attempt needs a
/// fresh scope: the outbox keeps the messages of a failed attempt in memory, and a fresh DbContext must re-read
/// the row.
/// </remarks>
public sealed partial class CommandDispatcher(IServiceScopeFactory scopeFactory, ILogger<CommandDispatcher> logger) : ICommandDispatcher
{
    public const int MaxAttempts = 3;

    public static readonly Error ConcurrentUpdate = Error.Conflict(
        "request.concurrent_update",
        "The resource was changed by another request. Retry the request.");

    public async Task<Result<TResponse>> DispatchAsync<TCommand, TResponse>(TCommand command, CancellationToken cancellationToken)
        where TCommand : ICommand<TResponse>
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<TCommand, TResponse>>();
            try
            {
                return await handler.HandleAsync(command, cancellationToken);
            }
            catch (ConcurrencyConflictException) when (attempt < MaxAttempts)
            {
                LogRetry(logger, typeof(TCommand).Name, attempt);
            }
            catch (ConcurrencyConflictException)
            {
                LogGaveUp(logger, typeof(TCommand).Name, attempt);
            }
        }

        return Result.Failure<TResponse>(ConcurrentUpdate);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Command} hit a concurrency conflict on attempt {Attempt}; retrying with fresh state")]
    private static partial void LogRetry(ILogger logger, string command, int attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Command} still conflicted after {Attempt} attempts")]
    private static partial void LogGaveUp(ILogger logger, string command, int attempt);
}
