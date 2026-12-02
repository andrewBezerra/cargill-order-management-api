using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderManagement.Application.Abstractions.Persistence;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
/// Deletes expired idempotency keys every <c>Idempotency:CleanupInterval</c>, so the table only holds keys still
/// within their lifetime.
/// Runs in the worker. Expired keys are already ignored by the API, so a late cleanup is harmless.
/// </summary>
public sealed partial class IdempotencyKeyCleanup(
    IServiceScopeFactory scopeFactory,
    IdempotencyOptions options,
    TimeProvider clock,
    ILogger<IdempotencyKeyCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.CleanupInterval, clock);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
                var removed = await store.DeleteExpiredAsync(clock.GetUtcNow(), stoppingToken);
                LogRemoved(logger, removed);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, e);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} expired idempotency keys")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Idempotency key cleanup failed; it will run again on the next tick")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
