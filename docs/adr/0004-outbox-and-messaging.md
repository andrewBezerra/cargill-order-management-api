# 0004 — Transactional outbox and PostgreSQL queue with Wolverine; separate worker

**Context.** Orders must support asynchronous processing reliably. Publishing to a broker after the database commit
loses the event if the process crashes in between. Publishing before the commit announces orders that may never
exist.

**Decision.**
- **Transactional outbox.** Events are written in the same save as the order (see
  [0003](0003-single-savechanges-per-command.md)), and Wolverine 6.67 delivers them afterwards.
- **Transport.** Wolverine's **PostgreSQL queue** (`wolverine_queues.wolverine_queue_orders`), with no broker.
- **Envelope storage per application.** The API and the worker each have their own envelope schema
  (`wolverine_api`, `wolverine_worker`), as Wolverine recommends.
- **A separate `OrderManagement.Worker` host** consumes the queue:
  - a durable inbox deduplicates redeliveries;
  - `RetryWithCooldown`, then scheduled retries, then the dead-letter table;
  - the handler is idempotent (only a `Pending` order is confirmed).
- **Explicit handler discovery.** Wolverine's conventional discovery is disabled, because our use-case handlers match
  its naming conventions. Each host registers its message handlers by type.
- **We keep our own transactions.** Wolverine's transactional middleware is not used.
- **Event contracts carry only primitives** (`OrderPlacedIntegrationEvent`, `OrderCancelledIntegrationEvent`), so the
  wire format does not change when domain types change.

**Alternatives.**
- **RabbitMQ or Azure Service Bus:** more throughput and push delivery, at the cost of one more service in every
  environment and in the reviewer's compose. In Wolverine, the switch is a transport configuration change.
- **MassTransit:** now commercially licensed.
- **A hand-written outbox poller:** more code to get right (claiming, retries, dead letters, recovery).

**Consequences.**
- No order without its event, and no event without its order.
- Delivery survives crashes, and duplicates are harmless.
- The cost is polling latency (a placed order is typically confirmed within 1–5 s) and some database load per poll,
  both acceptable at this scale.
