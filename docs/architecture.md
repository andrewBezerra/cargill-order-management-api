# Architecture

## Context

```mermaid
flowchart LR
    client([API consumer]) -- "HTTPS + JWT" --> api[Order Management API<br/>ASP.NET Core]
    api -- "SQL (orders, outbox)" --> db[(PostgreSQL 16)]
    worker[Order Worker<br/>.NET generic host] -- "SQL (queue, orders)" --> db
    api -. "OrderPlaced / OrderCancelled<br/>via outbox + PostgreSQL queue" .-> worker
```

Two deployable processes share one database:

- **API**: handles HTTP, owns the migrations, and writes orders together with the events they produce.
- **Worker**: consumes those events and does the asynchronous processing. Here that means confirming placed orders;
  in a real system it would be payment authorisation or warehouse allocation.

Splitting the two lets the worker scale, fail and deploy independently, and keeps slow processing out of the request
path.

## Layers (Clean Architecture)

```mermaid
flowchart TB
    api[Api<br/>endpoints, auth, problem details] --> app
    worker[Worker<br/>message handlers] --> app
    api --> infra
    worker --> infra
    infra[Infrastructure<br/>EF Core, repositories, outbox, Wolverine] --> app
    app[Application<br/>use cases, ports, validation] --> domain[Domain<br/>Order aggregate, rules]
```

Dependencies point inwards. The **Domain** references only the base library. The **Application** layer defines the
*ports*: repositories, read stores, the unit of work and the user context. **Infrastructure** implements them.
`Api` and `Worker` are composition roots: they wire everything together, and the only place they touch
`Infrastructure` is DI registration. `tests/OrderManagement.ArchitectureTests` enforces this on the compiled
assemblies, so a wrong reference fails the build ([ADR 0001](adr/0001-clean-architecture.md)).

| Principle | Where it shows |
|---|---|
| Single responsibility | One handler per use case. Endpoints only translate HTTP. Decorators carry the cross-cutting concerns. |
| Open/closed | Validation and logging are added as decorators around every handler, without touching the handlers. |
| Liskov substitution | Unit tests swap in in-memory ports; integration tests replace one port with a failing one. |
| Interface segregation | Small, role-specific ports: `IOrderRepository`, `IOrderReadStore`, `IIdempotencyStore`, `IOrderNumberGenerator`… |
| Dependency inversion | Use cases depend on ports. EF Core, Npgsql and Wolverine stay in Infrastructure. |

## The order aggregate

```
Pending ──► Confirmed ──► Shipped ──► Delivered
   │            │
   └────────────┴──► Cancelled
```

`Order` is the consistency boundary, and every rule lives in its methods:
- **Placement:** an order has at least one item, at most 50, with each product appearing once and quantities from
  1 to 1000. Prices are a snapshot of the catalog price at the moment of placement.
- **Transitions:** which status changes are legal, and that a repeated cancellation is a no-op.

Expected failures, such as cancelling a shipped order, return a `Result` with a stable error code. Exceptions are
reserved for programming errors.

## CQRS, and where it stops

Commands and queries take different paths, inside one process and one database ([ADR 0002](adr/0002-cqrs-without-a-mediator-library.md)):

- **Commands** (create, cancel, confirm) load the aggregate through a repository, apply the domain rules and commit
  once.
- **Queries** (get, list, products) go to read stores. They project straight to the response shape with
  `AsNoTracking`, never load aggregates and never change state.

There is deliberately **no separate read model or read database**. The reads are simple, the same indexes serve both
sides, and a projected read model would add eventual consistency, which would turn "I just created it and can't see
it" into a support case, without a performance problem to solve. The split is in the code, so moving the read side to
a replica or a projection later touches only the read stores.

Handlers are plain classes behind our own `ICommandHandler<,>` / `IQueryHandler<,>` interfaces. No mediator library
is used: the pattern costs a few dozen lines, and MediatR now requires a commercial licence.

## Validation: each rule in one place

| Level | What it checks | Failure |
|---|---|---|
| HTTP binding | Well-formed JSON, correct types (strict numbers), body ≤ 100 KB (configurable), `Idempotency-Key` present | `400 request.malformed`, `413`, `400 request.invalid` |
| Application (FluentValidation, as a decorator on every handler) | Input rules: identifiers' format, 1–50 items, quantity 1–1000, no repeated product, key format, paging limits | `400 request.invalid` with `errors` per JSON path |
| Use case | Rules that need data: products exist and are active, stock, ownership, idempotency | `422`, `409`, `403`, `404` with a stable `code` |
| Domain | Invariants that hold no matter who calls (an order has items, legal transitions) | Business failure as `Result`; an impossible state throws (programming error) |
| Database | The same invariants again, as `CHECK`, unique and foreign keys | Last line of defence (see [database.md](database.md)) |

The application validator and the aggregate share their limits (`Order.MaxItems`, `OrderItem.MaxQuantity`,
`Identifier.MaxLength`), so the two layers cannot drift apart.

## Error handling

Expected failures are values, not exceptions:

```
Domain / use case ──Result<T> + Error(code, message, type)──► endpoint ──ProblemMapping──► RFC 9457 problem
```

- `ErrorType` decides the HTTP status at the edge, and only there (Validation→400, Forbidden→403, NotFound→404,
  Conflict→409, Unprocessable→422). The core never knows about HTTP.
- `code` is part of the contract (see [api.md](api.md#status-codes-and-error-codes)).
- Unexpected exceptions reach `GlobalExceptionHandler`, which:
  - logs them with the trace id;
  - returns a generic 500 with only `code: server.error` and the `traceId`.
- A test injects a failure whose message holds a fake connection string, and asserts that the string, the
  exception type and the class name never reach the response.

## Request flow: creating an order

```mermaid
sequenceDiagram
    participant C as Client
    participant E as Endpoint
    participant D as CommandDispatcher
    participant H as CreateOrderCommandHandler
    participant DB as PostgreSQL
    C->>E: POST /api/orders + Idempotency-Key
    E->>D: CreateOrderCommand
    D->>H: (new DI scope) logging → validation → handler
    H->>DB: find idempotency key (customer, key)
    alt same key, same body
        H-->>C: 201 stored response + Idempotent-Replayed: true
    end
    H->>DB: read products (price, stock, active)
    H->>DB: nextval(order_number_seq)
    H->>DB: one SaveChanges: order + items + idempotency record + outbox row
    H-->>C: 201 Created, Location: /api/orders/ORD-10001
```

## Transactions

**A command commits exactly once.** In that single `SaveChanges`, which EF Core runs as one database transaction,
go:
- the order and its items;
- the idempotency record;
- the outbox row for each event raised by the aggregate.

Wolverine's envelope tables are mapped into the `DbContext`, so publishing an event only adds a row to the change
tracker, and it commits or rolls back together with the order.

Two consequences:

- No explicit `BeginTransaction` is needed, so Npgsql's retrying execution strategy (`EnableRetryOnFailure`) can
  replay a failed save after a transient error. Wolverine's documentation flags the combination of explicit
  transactions and retrying strategies as unsafe; this design avoids it.
- Reads before the save are not in the transaction. Integrity does not depend on them: unique keys and optimistic
  concurrency catch any interleaving.

## Concurrency

| Race | Guard | Outcome |
|---|---|---|
| Same `Idempotency-Key` twice at once | Primary key on `(customer_id, key)` | One order; the other request gets `409 idempotency.concurrent_request` |
| Two cancellations of one order | Optimistic concurrency on PostgreSQL's `xmin` | Both get 200; one `OrderCancelled` event |
| Cancellation vs. the worker's confirmation | `xmin`, then re-evaluation | Always ends `Cancelled` (Confirmed is cancellable) |
| Two orders for the last unit | none (stock is validated, not reserved) | Both succeed; see [trade-offs](assumptions-and-tradeoffs.md#stock) |

On a concurrency conflict the `CommandDispatcher` retries the whole command, up to three times, **in a fresh DI
scope**:
- the retry re-reads the row and applies the rule to its current state, instead of failing on timing;
- a fresh scope is required because the outbox keeps the messages of a failed attempt in memory, and the retry must
  not publish them.

## Asynchronous processing and reliability

```mermaid
sequenceDiagram
    participant API
    participant DB as PostgreSQL
    participant W as Worker
    API->>DB: commit order + outbox row (same transaction)
    API->>DB: move envelope to queue table wolverine_queue_orders
    W->>DB: DELETE … FOR UPDATE SKIP LOCKED (claim message)
    W->>DB: inbox row (dedupe) → ConfirmOrderCommand → commit
    Note over W: failure → retries with cooldown → scheduled retries → dead-letter table
```

Each guarantee and its mechanism ([ADR 0004](adr/0004-outbox-and-messaging.md)):

| Guarantee | Mechanism |
|---|---|
| No order without its event, and no event without its order | Transactional outbox in the same save |
| Delivery survives crashes and restarts | Durable PostgreSQL queue; envelopes left after a crash are recovered by Wolverine's durability agent |
| Messages are not lost or processed twice by competing workers | `FOR UPDATE SKIP LOCKED` claims; durable inbox deduplicates redeliveries (5 min window) |
| Duplicates outside the inbox window are harmless | The handler is idempotent: only a `Pending` order is confirmed, anything else is skipped |
| Transient failures do not lose messages | `RetryWithCooldown` (100 ms, 500 ms, 2 s), then scheduled retries (10 s, 30 s, 1 min), both configurable in `Messaging:Retry`, then the dead-letter table, from which messages can be replayed |
| Poison messages do not block the queue | Unexpected failures go straight to the dead-letter table |

**Why a PostgreSQL queue and not a broker.** The transport is configuration in Wolverine, so moving to RabbitMQ or
Azure Service Bus changes the topology code, not the handlers. Until throughput requires a broker, the database
already in the stack gives durable messaging with one fewer service to run.

**Latency.** The queue is polled, so a placed order is confirmed a few seconds later, typically 1 to 5 s.

## Security

- **Authentication:** JWT bearer, with signature, issuer, audience, lifetime and the HS256 algorithm all validated.
  Every endpoint requires a token by default (fallback policy). Only the health checks and, in Development, the
  token endpoint, Swagger UI and OpenAPI document are anonymous.
- **Authorization:** a customer reaches only their own orders, and administrators reach all of them. Reading or
  cancelling another customer's order returns **404**, so it does not reveal that the order exists. Listing another
  customer's orders returns **403**, because the customer id is already in the request. The `customerId` in the
  creation body must match the token.
- **Input:**
  - all input is validated, and identifiers follow a strict pattern (`\z`-anchored, so a trailing newline cannot slip
    through);
  - JSON numbers are strict, so a string is not accepted where a number is expected;
  - request bodies are limited to 100 KB by default (`RequestLimits:MaxBodyBytes`). The limit is sized from the
    payload, not guessed:
    - the largest valid order (50 items, 50-character ids) is about 4 KB of compact JSON, and about 19 KB indented
      with every character escaped, so the limit leaves several times the worst legitimate case;
    - 100 KB is also the default of Azure API Management's JSON validation policy. Infrastructure defaults of 1 MB to
      30 MB (nginx, API gateways, Kestrel) are general-purpose ceilings meant to allow uploads;
    - OWASP API4:2023 asks for a limit on every payload without fixing a number. The shape limits (items, string
      lengths) are the first defence, and the byte limit refuses an oversized body before the parser reads it.
- **Output:** errors are RFC 9457 problem details with a stable `code` and a `traceId`. Unexpected exceptions
  become a generic 500: the exception is logged and never returned. Responses carry `nosniff`, `X-Frame-Options:
  DENY`, a `default-src 'none'` CSP, `Referrer-Policy: no-referrer` and `Cache-Control: no-store`.
- **Abuse:**
  - Writes and reads are rate-limited per token subject. The anonymous endpoints (health checks and the dev token)
    are limited per client address.
  - Rejections are a 429 problem response with `Retry-After`. A client that accepts no JSON gets the bare status, not
    an error.
  - The readiness check runs `SELECT 1` on a pooled connection, so probing it never opens new database connections.
- **Host filtering:** in Development, `AllowedHosts` admits only `localhost`, `127.0.0.1` and `[::1]`. A web page
  that rebinds its own DNS name to the loopback address cannot reach the local API and its dev token endpoint.
  Production lists its real host names.
- **Secrets:** nothing secret is committed.
  - Connection strings come from user-secrets or environment variables.
  - In Development the signing key is random per start, because the same process issues and validates the tokens.
    Outside Development a configured key is required, and startup fails without one.
  - The database runs under a login that owns only its database, with no superuser rights. That holds in docker
    compose too:
    - an init script creates `order_management_app`;
    - the server's bootstrap superuser is used only to initialise it;
    - both passwords must be supplied, with no default value;
    - the database port is not published on the host.

## Technology choices

| Concern | Choice | Why (and what was rejected) |
|---|---|---|
| Runtime | .NET 10 (LTS) | Supported until November 2028. .NET 11 (STS, November 2026) was available but has a shorter support window; the framework-bound packages stay on their 10.x line. |
| Web | ASP.NET Core Minimal APIs with typed results | Thin endpoints and an accurate OpenAPI document straight from the signatures |
| Persistence | EF Core 10 + Npgsql, `EFCore.NamingConventions` (snake_case) | Migrations, LINQ projections, `xmin` concurrency |
| Messaging | Wolverine 6.67 (MIT): EF Core outbox, PostgreSQL transport | Mature outbox, inbox, retries and dead letters. MassTransit now requires a commercial licence. |
| Use-case dispatch | Own interfaces + Scrutor decorators | MediatR now requires a commercial licence; the pattern is a few dozen lines |
| Validation | FluentValidation 12 | Declarative rules, per-field messages |
| API docs | `Microsoft.AspNetCore.OpenApi` + Swagger UI | The brief asks for Swagger/OpenAPI; the document is generated natively |
| Logging, telemetry | Serilog, OpenTelemetry (OTLP) | Structured logs; vendor-neutral traces and metrics |
| Tests | xUnit v3 on Microsoft.Testing.Platform, Shouldly, Testcontainers, ArchUnitNET, Stryker.NET | FluentAssertions and Verify now require paid licences or sponsorship; NetArchTest is unmaintained since 2021 |

Every package is on its latest stable version, checked against NuGet on 2026-12-02. The exception is the
framework-bound ones, kept on 10.x because the target is .NET 10. Versions are pinned centrally in
`Directory.Packages.props`.

## Engineering quality

- **Compiler and analyzers:**
  - nullable reference types on, and warnings are errors;
  - the .NET analyzers at `latest-recommended`, plus SonarAnalyzer.CSharp;
  - code style is enforced on build from `.editorconfig`.
- **`build.ps1`** is the local quality gate: format check, warnings-as-errors build, all tests with coverage per
  project, a ReportGenerator summary and optional Stryker.NET mutation testing.
- **Static analysis**, run on 2026-12-02 against the shared SonarQube and Semgrep servers:

  | Tool | Result |
  |---|---|
  | SonarQube 26.5 | Quality gate **passed**: 0 bugs, 0 vulnerabilities, 0 code smells, 0 security hotspots, 0% duplication, coverage 94.7%, A ratings |
  | Semgrep 1.187 (`p/csharp`, `p/secrets`, `p/dockerfile`) | 71 rules, 114 files: **0 findings** |
  | Claude Security (a multi-agent review, `high` effort, every finding checked by an independent panel) | 4 findings: 1 medium, 3 low; all fixed, each with a test that fails without the fix (see below) |

  The Claude Security findings, and how each was fixed:

  | Finding | Fix |
  |---|---|
  | Anonymous `/health/ready` had no rate limit, and each call opened a database connection | Per-address rate limit on both health checks; readiness is `SELECT 1` on a pooled connection |
  | Compose ran the API as the PostgreSQL superuser, with a committed fallback password | Separate non-superuser application role; no default passwords; database port not published |
  | An oversized body with a non-JSON `Accept` header became a logged 500 instead of a 413 | `TryWriteAsync` for the 413 and 429 problem responses |
  | Development accepted any `Host` header, so a DNS-rebinding page could reach the dev token endpoint | `AllowedHosts` restricted to loopback names in Development |
- **Tests:**
  - 223 tests;
  - line coverage of 88.9% (Domain 95%, Application 96%);
  - mutation score of Domain 86.5% and Application 76.1%. The surviving mutants are explained in the
    [trade-offs](assumptions-and-tradeoffs.md#quality-metrics-last-local-run).

## Environments and configuration

| Environment | How it runs | Differences |
|---|---|---|
| Development (local `dotnet run`, docker compose) | API + worker + PostgreSQL | Migrations on startup, `POST /api/dev/token`, Swagger UI and `/openapi/v1.json`, random JWT key per start, readable console logs |
| Any other | Same binaries | No dev token endpoint, no Swagger UI; `Auth:SigningKey` required (startup fails without it); HSTS; JSON logs; migrations applied by the release pipeline |

Configuration is read from the standard .NET sources: `appsettings*.json`, user-secrets in Development, and
environment variables (`ConnectionStrings__OrderManagement`, `Auth__SigningKey`, …). Nothing secret is committed. The
full list is in the [README](../README.md#configuration).

## Observability

- **Logs:** structured logs via Serilog, as compact JSON in production and readable text in Development. Every use
  case logs its outcome code and duration, never request bodies.
- **Traces and metrics:** OpenTelemetry covers ASP.NET Core, Npgsql and Wolverine. A trace follows an order from the
  HTTP request, through the outbox, to the worker. Export is over OTLP when `OTEL_EXPORTER_OTLP_ENDPOINT` is set.
- **Health checks:** `/health/live` (process) and `/health/ready` (database). Compose uses the readiness check to
  start the worker only after the API has migrated.
