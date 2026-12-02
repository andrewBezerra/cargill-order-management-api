# Order Management API

A RESTful Web API to create, retrieve, list and cancel orders, built for the *Senior C#/.NET Web API Developer*
technical assessment. It validates product availability, calculates totals on the server, prevents duplicate orders
from repeated requests, persists to PostgreSQL and processes order events asynchronously in a separate worker.

**Stack:** .NET 10 (LTS) · ASP.NET Core Minimal APIs · EF Core 10 · PostgreSQL 16 · Wolverine (transactional outbox
and PostgreSQL queue) · FluentValidation · Serilog · OpenTelemetry · xUnit v3 · Testcontainers.

| Document | What it covers |
|---|---|
| [docs/architecture.md](docs/architecture.md) | Layers, CQRS, request and message flows, transactions, reliability, security |
| [docs/database.md](docs/database.md) | Schema, constraints, indexes and why each exists |
| [docs/api.md](docs/api.md) | Endpoints, headers, status codes, error codes, examples |
| [docs/assumptions-and-tradeoffs.md](docs/assumptions-and-tradeoffs.md) | Assumptions, trade-offs and what is not implemented |
| [docs/adr/](docs/adr/) | One decision record per significant decision |

## Quick start (Docker or Podman)

The two database passwords have no default, so none is ever committed. Generate them once per shell:

```bash
export POSTGRES_ADMIN_PASSWORD=$(openssl rand -hex 16) APP_DB_PASSWORD=$(openssl rand -hex 16)
docker compose up --build          # or: podman compose up --build
```

```powershell
# PowerShell
$env:POSTGRES_ADMIN_PASSWORD = [guid]::NewGuid().ToString('N'); $env:APP_DB_PASSWORD = [guid]::NewGuid().ToString('N')
docker compose up --build
```

This starts PostgreSQL 16, the API (which applies the migrations) and the worker (which starts once the API is
healthy). Then open **http://localhost:8080/swagger**. If port 8080 is taken, set `API_PORT=8088` as well.

- `POSTGRES_ADMIN_PASSWORD` belongs to the server's bootstrap superuser, which is used only to initialise the
  database.
- On first start, `docker/postgres/init` creates the application's own login, `order_management_app`, with
  `APP_DB_PASSWORD`. That login has no superuser rights and owns only the `order_management` database.
- The database port is not published on the host.
- To start again from an empty database: `docker compose down -v`.

The compose stack runs in the `Development` environment on purpose: it enables the Swagger UI and a **dev-only token
endpoint**, so the API can be tried without an identity provider.

### Try it

1. Get a token: `POST /api/dev/token` with `{"customerId": "CUST-1001"}` (or `{"role": "admin"}`).
2. In Swagger UI, click **Authorize** and paste the `accessToken`.
3. Create the order from the brief, with a new `Idempotency-Key` (any UUID):

```bash
TOKEN=$(curl -s -X POST localhost:8080/api/dev/token -H 'Content-Type: application/json' \
  -d '{"customerId":"CUST-1001"}' | jq -r .accessToken)

curl -i -X POST localhost:8080/api/orders \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -H "Idempotency-Key: $(uuidgen)" \
  -d '{"customerId":"CUST-1001","items":[{"productId":"PROD-001","quantity":2},{"productId":"PROD-002","quantity":1}]}'
```

The response is the brief's example (`ORD-10001`, `Pending`, `totalAmount: 150.00`). A few seconds later
`GET /api/orders/ORD-10001` shows `Confirmed`: the worker processed the `OrderPlaced` event. Repeating the `POST` with
the same `Idempotency-Key` returns the same order with `Idempotent-Replayed: true` instead of creating a second one.

[`OrderManagement.http`](OrderManagement.http) has the full flow for Visual Studio, Rider or the VS Code REST Client.

### Sample catalog

| Product | Price | Stock | Note |
|---|---|---|---|
| PROD-001 Wireless Mouse | 50.00 | 100 | from the brief's example |
| PROD-002 USB-C Hub | 50.00 | 50 | from the brief's example |
| PROD-003 Mechanical Keyboard | 120.00 | 25 | |
| PROD-004 Laptop Stand | 35.90 | 0 | out of stock → `409 stock.insufficient` |
| PROD-005 HD Webcam | 89.99 | 10 | inactive → `422 product.unavailable` |

## Running without containers

Requirements: .NET SDK 10 and a PostgreSQL 13+ database the application role owns.

```bash
dotnet user-secrets set ConnectionStrings:OrderManagement "<connection string>" --project src/OrderManagement.Api
dotnet user-secrets set ConnectionStrings:OrderManagement "<connection string>" --project src/OrderManagement.Worker

ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/OrderManagement.Api --urls http://localhost:8080
DOTNET_ENVIRONMENT=Development dotnet run --project src/OrderManagement.Worker
```

`tools/db/create-dev-database.cs` creates the database and a least-privilege login on a shared server and stores the
connection string in both projects' user-secrets: `dotnet run tools/db/create-dev-database.cs -- <host>`, with an
administrator connection string in the `PostgresDev` environment variable. It never prints a credential.

### Configuration

| Key | Default | Purpose |
|---|---|---|
| `ConnectionStrings:OrderManagement` | — (required) | PostgreSQL connection string (API and worker) |
| `Auth:SigningKey` | random per start in Development | HMAC key (≥ 32 bytes) for JWTs; **required** outside Development |
| `Auth:Issuer` / `Auth:Audience` | `order-management` / `order-management-api` | Token validation |
| `Database:ApplyMigrationsOnStartup` | `true` in Development | Only the API migrates; elsewhere use a migration bundle |
| `RateLimiting:WritesPerMinute` / `ReadsPerMinute` | 30 / 300 | Per caller (token subject) |
| `RateLimiting:HealthChecksPerMinute` / `DevTokensPerMinute` | 60 / 10 | Per client address (anonymous endpoints) |
| `RequestLimits:MaxBodyBytes` | 102400 (100 KB) | Largest accepted request body; larger ones get `413 request.too_large`. The largest valid order is about 19 KB at worst. |
| `AllowedHosts` | `*`; in Development `localhost;127.0.0.1;[::1]` | Host header filtering. In Development it blocks DNS-rebinding pages from reaching the local API. **Set it to the real host names in production.** |
| `Idempotency:KeyLifetime` / `CleanupInterval` | `1.00:00:00` / `00:15:00` | How long an `Idempotency-Key` protects against duplicates; how often the worker deletes expired keys |
| `Database:MaxRetryCount` | 3 | Retries of a save after a transient database failure |
| `Messaging:Retry:Cooldowns` / `Scheduled` | `[0.1 s, 0.5 s, 2 s]` / `[10 s, 30 s, 1 min]` | Worker: in-process retries, then rescheduled retries, then the dead-letter table |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | unset | When set, traces and metrics are exported over OTLP |
| `OTEL_SERVICE_NAME` | `order-management-api` / `order-management-worker` | Service name in traces and metrics |

## Tests and quality gate

```powershell
./build.ps1             # format check, build (warnings as errors), all tests, coverage report
./build.ps1 -Mutation   # plus Stryker.NET mutation testing on Domain and Application
```

Integration tests start a disposable PostgreSQL 16 with Testcontainers, so Docker or Podman must be running
(with Podman on Windows, the machine's Docker-compatible pipe is used automatically).

Every test class carries a `Type` trait (`UnitTests`, `IntegrationTests` or `ArchitectureTests`), and every test a
readable display name. To run one kind only, for example without Docker:

```bash
dotnet test --solution OrderManagement.slnx -- --filter-not-trait "Type=IntegrationTests"
```

| Suite | Tests | What it proves |
|---|---|---|
| `Domain.UnitTests` | 64 | Order lifecycle, totals, invariants, value objects |
| `Application.UnitTests` | 58 | Use cases with in-memory ports: idempotency, pricing, stock, authorization, retries |
| `Api.IntegrationTests` | 79 | Real HTTP + real PostgreSQL: the brief's contract, rules, security, concurrency, outbox, worker end to end, OpenAPI snapshot |
| `ArchitectureTests` | 22 | Dependency rule between layers and design conventions |

Coverage (lines): Domain 95%, Application 96%, Infrastructure 94%, API 85%. Mutation score (Stryker.NET): Domain 86.5%, Application 76.1%. See `coverage/index.html` after a run.

## Requirements coverage

| Brief | Where |
|---|---|
| Create an order with one or more products | `POST /api/orders` · `CreateOrderCommandHandler` · `Order.Place` |
| Validate product availability | Unknown/inactive → 422, stock below quantity → 409 (checked before the order is created) |
| Calculate the total on the backend | Prices come from the catalog; the request has no price field; amounts keep two decimals |
| Retrieve an order by ID | `GET /api/orders/{id}` (`ORD-10001`); another customer's order is a 404 |
| List customer orders with pagination | `GET /api/orders?customerId=&page=&pageSize=` (newest first, `pageSize` ≤ 100) |
| Cancel if the status permits | `POST /api/orders/{id}/cancel`: Pending/Confirmed → Cancelled; Shipped/Delivered → 409; repeat → 200 |
| Prevent duplicate orders from repeated requests | Required `Idempotency-Key`, stored with the order in one transaction ([ADR 0005](docs/adr/0005-idempotency-key.md)) |
| Support asynchronous order processing | Transactional outbox + PostgreSQL queue + worker host ([ADR 0004](docs/adr/0004-outbox-and-messaging.md)) |
| Appropriate status codes, no internal details | RFC 9457 problem details with stable `code`; unexpected errors → generic 500 with `traceId` |
| SOLID, Clean Architecture, CQRS, DI | [docs/architecture.md](docs/architecture.md), [ADR 0001](docs/adr/0001-clean-architecture.md), [ADR 0002](docs/adr/0002-cqrs-without-a-mediator-library.md) |
| Transactions, security, database performance, messaging reliability | [docs/architecture.md](docs/architecture.md), [docs/database.md](docs/database.md) |
| Unit tests, Swagger/OpenAPI | `tests/`, Swagger UI at `/swagger`, document at `/openapi/v1.json` |

## Incomplete requirements and assumptions

Every functional requirement and business rule of the brief is implemented and covered by tests. The points below
are where the implementation stops short, or where the brief was silent and an assumption was made. The details and
alternatives are in [assumptions and trade-offs](docs/assumptions-and-tradeoffs.md).

**Limitations, known and accepted:**

1. **Stock is validated, not reserved.** Stock is checked before the order is created, as the brief requires, but
   orders do not decrement it, and cancelling releases nothing. So two simultaneous orders for the last unit both
   succeed. The reservation design (an atomic conditional `UPDATE` in the order's transaction, release on cancel) is
   described in the [trade-offs](docs/assumptions-and-tradeoffs.md#stock), and a test pins the current behaviour.
2. **Fulfilment has no endpoint.** `Shipped` and `Delivered` exist so that the "non-cancellable state" rule can be
   enforced, but nothing in the API moves an order into them.
3. **Authentication uses self-issued tokens in Development** (`POST /api/dev/token`). A production deployment would
   validate tokens from the organisation's identity provider; only the JWT bearer settings change.
4. **No hosted CI pipeline.** The quality gate runs locally (`build.ps1`). SonarQube and Semgrep were run against
   the code and pass: see [architecture](docs/architecture.md#engineering-quality).

**Assumptions, where the brief was silent:**

- **Ownership:** customers and the product catalog are managed by other systems. This service keeps the customer id
  and reads the catalog, seeded for the demo.
- **Identity:** the `customerId` in the request must match the authenticated customer. Administrators can act on
  any customer's orders.
- **Repeated requests:** clients send an `Idempotency-Key` header with each create request. The brief's example shows
  only the body; the header is required so that "repeated requests must not create duplicate orders" holds.
- **Asynchronous processing:** a placed order is `Pending`, and a separate worker confirms it from a reliably
  delivered event. In a real system this is where payment or allocation would happen.
- **Cancelling:** `Pending` and `Confirmed` orders can be cancelled; `Shipped` and `Delivered` cannot. Cancelling a
  cancelled order succeeds without changes.
- **Money and prices:** one currency, two decimal places. Prices are fixed at the moment the order is placed.
- **Shapes the brief did not define:** the list response envelope, the cancel response (the order), and the error
  format (RFC 9457 problem details with a stable `code`).

## Beyond the requirements

`GET /api/products` (read-only catalog), the dev token endpoint, per-caller rate limiting, security headers, health
checks (`/health/live`, `/health/ready`), structured logging and OpenTelemetry, a worker with retry and dead-letter
policies, architecture tests, an OpenAPI contract snapshot and mutation testing.

## Repository layout

```
src/
  OrderManagement.Domain           Order aggregate, value objects, rules, domain events (no dependencies)
  OrderManagement.Application      Use cases (commands/queries), validation, ports, decorators, dispatcher
  OrderManagement.Infrastructure   EF Core, repositories, read stores, outbox, Wolverine topology, migrations
  OrderManagement.Api              Minimal API endpoints, auth, problem details, OpenAPI, composition root
  OrderManagement.Worker           Message handlers for order events, retry/dead-letter policy
tests/                             Unit, integration, architecture tests
tools/db/                          Development database bootstrap
docs/                              Architecture, database, API, trade-offs, ADRs
```

### Notes on the first start

On an empty database EF Core logs one `Failed executing DbCommand` error while it probes for the migrations history
table, then creates it. It is harmless and appears only on the first start. Wolverine's "found no handlers" warning in
the API is expected too: the API only publishes messages; the worker handles them.
