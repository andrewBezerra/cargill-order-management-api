# 0003 — One `SaveChanges` per command; optimistic concurrency with retry in a fresh scope

**Context.**
- Creating an order writes the order, its items, an idempotency record and an outgoing event, and these must be
  atomic.
- Npgsql's `EnableRetryOnFailure` retries transient failures, but it rejects user-initiated transactions unless the
  whole unit is wrapped in the execution strategy.
- Wolverine's documentation flags explicit transactions combined with a retrying strategy as unsafe.
- Cancellations can race each other, and they can race the worker's confirmation.

**Decision.**
- **One commit per command.** Every command commits through exactly one `SaveChanges`, which EF Core runs as one
  transaction. The Wolverine envelope tables are mapped into the `DbContext`, so outbox rows join that same save.
- **No explicit transactions.** Reads before the save are outside the transaction; integrity comes from unique keys and
  optimistic concurrency on PostgreSQL's `xmin`.
- **Retry on conflict.** On a concurrency conflict, `CommandDispatcher` runs the command again in a **new DI scope**,
  up to three times. The retry re-reads the row and re-applies the rule. A fresh scope matters because the outbox
  keeps a failed attempt's messages in memory, and they must not be published.
- **Expired idempotency keys are renewed in place** (update, not delete and insert), so they fit the single save.

**Consequences.**
- Atomicity holds without transaction plumbing, and transient-failure retries work.
- Concurrent cancellations are both answered with 200 and produce one event.
- A cancellation that races the confirmation always ends `Cancelled`, because the rule decides, not the timing.
- The cost: a use case that needs several dependent writes in one transaction, such as decrementing stock with
  conditional updates, would have to run its transaction inside the execution strategy. See
  [0006](0006-stock-validated-not-reserved.md).
