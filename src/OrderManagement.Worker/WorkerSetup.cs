using Npgsql;
using OrderManagement.Application;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Infrastructure;
using OrderManagement.Infrastructure.Messaging;
using OrderManagement.Infrastructure.Persistence;
using OrderManagement.Worker.Handlers;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;

namespace OrderManagement.Worker;

/// <summary>Composition of the worker host, shared by Program and the integration tests.</summary>
public static class WorkerSetup
{
    public static IServiceCollection AddOrderWorker(this IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var retry = configuration.GetSection(MessageRetryOptions.Section).Get<MessageRetryOptions>() ?? new MessageRetryOptions();
        var cooldowns = retry.EffectiveCooldowns;
        var scheduled = retry.EffectiveScheduled;

        services
            .AddApplication()
            .AddInfrastructure(configuration, connectionString, MessagingConfiguration.WorkerEnvelopeSchema)
            .AddSingleton<IUserContext, SystemUserContext>()
            .AddHostedService<IdempotencyKeyCleanup>();

        services.AddWolverine(options =>
        {
            options.ConfigureOrderMessaging(connectionString, MessagingConfiguration.WorkerEnvelopeSchema);
            options.ListenToPostgresqlQueue(MessagingConfiguration.OrdersQueue);
            options.Discovery.IncludeType<OrderPlacedHandler>();
            options.Discovery.IncludeType<OrderCancelledHandler>();

            // Transient trouble (database errors, timeouts): quick in-process retries, then retries spread over
            // minutes, then the dead-letter table (wolverine_worker.wolverine_dead_letters), from where messages can
            // be replayed. The delays come from Messaging:Retry.
            options.OnException<NpgsqlException>().Or<TimeoutException>()
                .RetryWithCooldown(cooldowns)
                .Then.ScheduleRetry(scheduled)
                .Then.MoveToErrorQueue();
            options.OnException<InvalidOperationException>().MoveToErrorQueue();
        });

        return services;
    }
}

/// <summary>The worker acts as the system, never as a customer.</summary>
internal sealed class SystemUserContext : IUserContext
{
    public string? CustomerId => null;

    public bool IsAdmin => false;
}
