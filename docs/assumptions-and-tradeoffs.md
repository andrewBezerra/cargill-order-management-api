# Assumptions and trade-offs

## Assumptions

- **Customers are managed elsewhere.** The service stores only the customer identifier (`CUST-1001`). Identity comes
  from the access token; the `customerId` in the request body, which the brief's contract includes, must match it.
- **The catalog is managed elsewhere.** Products (code, name, price, stock, active flag) are read-only here and seeded
  for the demo. `GET /api/products` exists only to make the API explorable.
- **Prices are snapshotted.** An order keeps the unit price it was placed with; later price changes do not alter it.
- **One currency.** Amounts are plain decimals with two places, with no currency field, as in the brief's example.
- **Identifiers.** Customer and product ids are 1–50 letters, digits, `-` or `_`. Order ids follow the brief's
  `ORD-` + digits format.
- **Fulfilment is outside the brief.** `Shipped` and `Delivered` exist so that "cannot cancel after a non-cancellable
  state" is enforceable, but no endpoint moves an order into them.
- **"Asynchronous order processing"** is interpreted as: placing an order returns immediately as `Pending`, and a
  separate process completes it (here, `Pending → Confirmed`) from a reliably delivered event.

## Stock

**Decision:** stock is **validated, not reserved**. Creating an order checks that every quantity is within the
product's available stock, and rejects the order otherwise (`409 stock.insufficient`). It does not decrement stock,
and cancelling releases nothing.

**Consequences, accepted knowingly:**

- Two simultaneous orders for the last unit both succeed.
- Because orders do not consume stock, the check compares against the catalog figure, which this service never
  changes.

**Why.** The brief asks to *validate* availability before creating an order, and the catalog is owned elsewhere. Owning
stock movements is a significant extra responsibility, and it was scoped out deliberately.

**What reserving would look like** (the natural next step):

1. In the same `SaveChanges` as the order, decrement atomically per product:
   `UPDATE products SET stock_quantity = stock_quantity - @q WHERE id = @id AND stock_quantity >= @q`.
   Zero rows affected means insufficient stock. Update the products in a fixed order (by id) so that concurrent
   orders cannot deadlock. The `CHECK (stock_quantity >= 0)` constraint is the last line of defence.
2. Cancelling releases the quantities, in the same transaction as the status change. `OrderCancelled` already
   carries what a separate inventory service would need.
3. For long-lived carts or payment windows: reservations with an expiry (reserved vs. available stock), released by a
   scheduled job.

`CreateOrderRulesTests.CreateOrder_StockIsValidatedNotReserved_SoTheLastUnitCanBeOrderedTwice` documents the current
behaviour, so changing it is a visible, deliberate act.

## Trade-offs

| Decision | Alternative | Why this one |
|---|---|---|
| `Idempotency-Key` header, **required** | Optional key; deduplicate by content within a time window | A required key guarantees "repeated requests must not create duplicates". Content dedupe would block a customer who really wants two identical orders. The brief's example shows only the body; the headers are transport. |
| Replay returns the **original** response | Return the order's current state | This is the standard idempotency semantics: the retry gets the answer the first request should have received. The current state is one `GET` away. |
| Failed requests do **not** consume the key | Store failures too | A request rejected for stock or validation can be fixed and retried with the same key. |
| Offset pagination (`page`, `pageSize`) | Keyset (cursor) pagination | The brief fixes the parameters. The composite index keeps early pages cheap; deep pages scan skipped entries, and keyset would fix that without changing the index. |
| One database, CQRS in code | A separate read model or read replica | No read-scaling problem to solve, and a separate model brings eventual consistency. The split in code keeps the option open. |
| PostgreSQL as the message transport | RabbitMQ, Azure Service Bus, Kafka | Durable delivery with no extra infrastructure. The transport is Wolverine configuration, so moving to a broker does not touch the handlers. The cost is polling latency (seconds) and database load at high volume. |
| Wolverine for outbox and transport | A hand-written outbox poller; MassTransit | Battle-tested outbox, inbox, retries and dead letters, integrated with EF Core, MIT licensed. MassTransit now needs a commercial licence. |
| Own CQRS interfaces and dispatcher | MediatR, Mediator | Small, explicit code with no licensing question. MediatR now needs a commercial licence. |
| Expected failures as `Result`, not exceptions | Exceptions plus a global mapper | Failure is visible in signatures, cheap, and the code reads like the business rule. |
| Optimistic concurrency (`xmin`) with retry | Pessimistic `SELECT … FOR UPDATE` | Conflicts are rare and short. Retrying in a fresh scope re-applies the rule to the current state instead of holding locks. |
| Sequential public order numbers (`ORD-10001`) | Random public ids | The brief's format; readable for support. Safe only because authorization is per owner. |
| Self-issued dev tokens (Development only) | An identity provider in compose | Lets the evaluator try the API in one command. In production, the API would validate tokens from the organisation's identity provider (only the JWT bearer settings change). |
| HMAC (HS256) signing key | Asymmetric keys / JWKS | Enough for a single issuer that is also the validator. With an external identity provider, validation would use its JWKS. |
| Migrations on startup in Development only | Always on startup | Several instances migrating at once race. Releases should apply a migration bundle as a separate step. |
| Minimal APIs | MVC controllers | Less ceremony, typed results give an accurate OpenAPI document, and endpoints stay thin. |

## Not implemented

- Stock reservation (see [Stock](#stock)).
- Endpoints for fulfilment (`Shipped`, `Delivered`), product or customer management.
- An external identity provider, HTTPS termination and CORS: these belong to the deployment (ingress, gateway) and
  are left closed or off. HSTS is enabled outside Development.
- Hosted CI. The repository runs its quality gate locally with `build.ps1`: format, build, tests, coverage and
  mutation testing.

## Quality metrics (last local run)

| Metric | Value |
|---|---|
| Tests | 223 in four projects (Domain 64, Application 58, Api.IntegrationTests 79, Architecture 22), all passing |
| Line coverage | Domain 95%, Application 96%, Infrastructure 94%, API 85% (88.9% overall) |
| Mutation score (Stryker.NET) | Domain 86.5%, Application 76.1% |

The surviving mutants are:
- the texts of invariant exceptions, which are programming errors and not API output;
- one equivalent mutant: `+ 0.00m` versus `- 0.00m`, which both fix the scale at two places;
- mutations of static error fields, which mutation testing cannot activate per test (their codes are asserted by
  unit and integration tests);
- log calls, which no test observes.
