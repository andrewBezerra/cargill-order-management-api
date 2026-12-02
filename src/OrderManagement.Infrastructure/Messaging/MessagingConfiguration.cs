using OrderManagement.Application.IntegrationEvents;
using Wolverine;
using Wolverine.Postgresql;

namespace OrderManagement.Infrastructure.Messaging;

/// <summary>Messaging topology shared by the API (publisher) and the worker (consumer).</summary>
public static class MessagingConfiguration
{
    /// <summary>Durable queue, stored in PostgreSQL, that carries order events to the worker.</summary>
    public const string OrdersQueue = "orders";

    /// <summary>Schema of the queue tables. It must be the same in every process that publishes or listens.</summary>
    public const string TransportSchema = "wolverine_queues";

    /// <summary>Envelope storage (outbox, inbox, dead letters) of the API. One schema per application.</summary>
    public const string ApiEnvelopeSchema = "wolverine_api";

    /// <summary>Envelope storage (outbox, inbox, dead letters) of the worker.</summary>
    public const string WorkerEnvelopeSchema = "wolverine_worker";

    public static WolverineOptions ConfigureOrderMessaging(this WolverineOptions options, string connectionString, string envelopeSchema)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.ServiceName = envelopeSchema;

        // Our use-case handlers are named *Handler with HandleAsync, which Wolverine's conventions would pick up
        // as message handlers. Discovery is explicit: each host includes its own message handlers by type.
        options.Discovery.DisableConventionalDiscovery();

        options.UsePostgresqlPersistenceAndTransport(connectionString, envelopeSchema, transportSchema: TransportSchema);

        options.PublishMessage<OrderPlacedIntegrationEvent>().ToPostgresqlQueue(OrdersQueue);
        options.PublishMessage<OrderCancelledIntegrationEvent>().ToPostgresqlQueue(OrdersQueue);
        return options;
    }
}
