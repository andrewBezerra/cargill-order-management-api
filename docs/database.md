# Database design

PostgreSQL 16. The application tables live in the `orders` schema. Wolverine keeps its own schemas:
`wolverine_api` and `wolverine_worker` for the outbox, inbox and dead letters of each process, and `wolverine_queues`
for the queue. Names are `snake_case`. The schema is versioned as EF Core migrations
(`src/OrderManagement.Infrastructure/Persistence/Migrations`).

```mermaid
erDiagram
    orders ||--|{ order_items : contains
    products ||..o{ order_items : "priced from (by code, no FK)"
    orders {
        uuid id PK "UUIDv7"
        varchar number UK "ORD-10001, from order_number_seq"
        varchar customer_id
        varchar status "CHECK in (Pending, Confirmed, Shipped, Delivered, Cancelled)"
        numeric total_amount "18,2 · CHECK >= 0"
        timestamptz created_at
        timestamptz updated_at
        xid xmin "system column · optimistic concurrency"
    }
    order_items {
        uuid id PK
        uuid order_id FK "ON DELETE CASCADE"
        int line_number "CHECK >= 1 · UNIQUE (order_id, line_number)"
        varchar product_code "UNIQUE (order_id, product_code)"
        int quantity "CHECK 1..1000"
        numeric unit_price "18,2 · snapshot of the catalog price"
        numeric subtotal "18,2 · CHECK = unit_price * quantity"
    }
    products {
        uuid id PK
        varchar code UK "PROD-001"
        varchar name
        numeric unit_price "18,2 · CHECK >= 0"
        int stock_quantity "CHECK >= 0"
        bool is_active
    }
    idempotency_keys {
        varchar customer_id PK
        varchar key PK "Idempotency-Key header"
        char request_hash "SHA-256 of the canonical body"
        jsonb response "replayed verbatim"
        timestamptz created_at
        timestamptz expires_at "indexed for cleanup"
    }
```

## Integrity in the database, not only in code

The domain enforces every rule, and the database enforces them again, so a bug, a script or a future second writer
cannot store an impossible order:

| Constraint | Protects |
|---|---|
| `ck_orders_status` | Only known statuses |
| `ck_orders_total_amount_non_negative`, `ck_order_items_unit_price_non_negative`, `ck_products_*_non_negative` | No negative money or stock |
| `ck_order_items_quantity_range` | Quantities 1–1000, as the API promises |
| `ck_order_items_subtotal` | `subtotal = unit_price × quantity` on every line |
| `ix_order_items_order_id_product_code` (unique) | A product appears once per order |
| `ix_orders_number` (unique) | Public order numbers never repeat |
| `pk_idempotency_keys (customer_id, key)` | One outcome per key; the race between two identical requests is decided here |
| `fk_order_items_orders_order_id` | No orphan lines |

**Why `order_items.product_code` has no foreign key to `products`.** The catalog is maintained outside this service,
and an order line is a historical record: the code, price and quantity at the moment of purchase. A product removed
from the catalog later must not invalidate past orders.

## Keys and identifiers

- **Internal keys** are UUIDv7 (`Guid.CreateVersion7`). They are time-ordered, so B-tree inserts stay at the right
  edge of the index, unlike random UUIDv4, and they reveal nothing.
- **The public id** is the order number `ORD-` + a value from the `order_number_seq` sequence, which starts at 10001
  to match the brief's five-digit example. Sequences are not transactional, so a rolled-back order leaves a gap.
  That is fine: the numbers must be unique, not contiguous. Sequential numbers are guessable, which is acceptable
  only because authorization is per owner: another customer's order is a 404.

## Indexes and the queries they serve

| Index | Query |
|---|---|
| `ix_orders_customer_id_created_at_id (customer_id, created_at DESC, id DESC)` | `GET /api/orders?customerId=…`. It covers the filter, the sort and the stable tie-breaker, so a page is an index range scan with no sort step. The `COUNT` for `totalCount` uses the same index. |
| `ix_orders_number` | `GET /api/orders/{id}` and cancellation |
| `ix_order_items_order_id_product_code`, `ix_order_items_order_id_line_number` | Loading an order's items in request order; they also serve the foreign key |
| `ix_products_code` | Pricing an order: one `WHERE code IN (…)` round trip for all its items |
| `ix_idempotency_keys_expires_at` | The worker's periodic `DELETE … WHERE expires_at <= now()` |

## Performance notes

- **Reads project, they don't hydrate.** Queries select only the response columns with `AsNoTracking`. No aggregate
  is loaded and no change tracker is filled.
- **Pricing an order is one query.** All the order's products come back in a single round trip, never one query per
  item.
- **Every command is one round trip of writes.** A single `SaveChanges` batches the order, its items, the
  idempotency record and the outbox row.
- **Offset pagination**, as the brief specifies (`page`, `pageSize`, max 100). Deep pages scan the skipped index
  entries. If customers had thousands of orders, keyset (cursor) pagination over the same index would make every
  page cost the same; see the trade-offs document.
- **Optimistic concurrency uses `xmin`.** No version column to maintain: PostgreSQL bumps `xmin` on every update.
- **Money is `numeric(18,2)` in the database and `decimal` in .NET.** Never floating point. Amounts are normalised to
  two decimals in the domain, so `150` is returned as `150.00`, like the contract example.
- **Timestamps are `timestamptz` (UTC) with microsecond precision.** The domain truncates to microseconds, so a
  response built in memory is identical to the same order read back.

## Migrations

- **Development and docker compose:** the API applies the migrations on startup
  (`Database:ApplyMigrationsOnStartup`). Only the API does; the worker waits for the API's readiness check.
- **Other environments:** apply them as a release step, not at startup, because several instances would race. Use
  `dotnet ef migrations bundle` or the idempotent script:

```bash
dotnet ef migrations script --idempotent \
  --project src/OrderManagement.Infrastructure --startup-project src/OrderManagement.Api
```

Wolverine creates and upgrades its own schemas on startup. They are not part of the EF migrations.
