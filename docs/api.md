# API reference

The live, authoritative contract is the OpenAPI document: `/openapi/v1.json`, browsable at `/swagger` in Development.
A snapshot of it is versioned in `tests/OrderManagement.Api.IntegrationTests/Snapshots/openapi.v1.json`, so any
contract change shows up in review.

## Conventions

- **Authentication:** `Authorization: Bearer <JWT>` on every endpoint. Customer tokens carry a `customer_id` claim;
  administrator tokens carry the `admin` role. In Development, `POST /api/dev/token` issues test tokens.
- **JSON:** camelCase fields; enums as strings (`"Pending"`); amounts as numbers with two decimals (`150.00`); times
  in UTC ISO 8601 with `Z`. Numbers must be numbers: `"2"` is not accepted for a quantity. Unknown fields are ignored,
  including any price the client sends: the server prices every order.
- **Errors:** [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem details (`application/problem+json`). Each
  carries `status`, `title`, `detail`, `traceId` (to correlate with the server logs) and a stable `code` to switch on.
  Validation errors add `errors`, keyed by JSON path (`items[0].quantity`).

## Endpoints

### `POST /api/orders` — create an order

Headers: `Idempotency-Key` (**required**, 1–100 visible ASCII characters; send a new UUID per order).

```json
{
  "customerId": "CUST-1001",
  "items": [
    { "productId": "PROD-001", "quantity": 2 },
    { "productId": "PROD-002", "quantity": 1 }
  ]
}
```

`201 Created`, with `Location: /api/orders/ORD-10001`:

```json
{
  "id": "ORD-10001",
  "customerId": "CUST-1001",
  "status": "Pending",
  "totalAmount": 150.00,
  "createdAt": "2026-11-27T14:00:00Z",
  "items": [
    { "productId": "PROD-001", "quantity": 2, "unitPrice": 50.00, "subtotal": 100.00 },
    { "productId": "PROD-002", "quantity": 1, "unitPrice": 50.00, "subtotal": 50.00 }
  ]
}
```

Rules:
- the order has 1 to 50 items, and each product appears once;
- quantities go from 1 to 1000;
- `customerId` must be the token's customer, unless the caller is an administrator.

**Idempotency.** Repeating the request with the same key and the same body returns the original response, again as
`201`, with the header `Idempotent-Replayed: true`. No second order is created. Keys are scoped per customer and kept
for 24 hours by default (`Idempotency:KeyLifetime`):

| Situation | Response |
|---|---|
| Same key, same body | `201` replay of the original response, including its original `status` |
| Same key, different body | `422 idempotency.key_reused` |
| Same key, two requests at the same instant | one `201`, the other `409 idempotency.concurrent_request` |
| The first request failed (for example, out of stock) | the key is not consumed: retrying evaluates the request again |
| Key older than its lifetime (24 h by default) | treated as a new request |

### `GET /api/orders/{id}` — retrieve an order

`200` with the order. `404 order.not_found` when it does not exist, is malformed, or belongs to another customer, so
the response does not reveal which.

### `GET /api/orders?customerId=…&page=1&pageSize=20` — list a customer's orders

Newest first. `page` starts at 1 (default 1); `pageSize` is 1–100 (default 20). `customerId` is required.

```json
{ "items": [ { "id": "ORD-10002", "...": "..." } ], "page": 1, "pageSize": 20, "totalCount": 2, "totalPages": 1 }
```

Customers can list only their own orders: another `customerId` is `403 order.list_forbidden`.

### `POST /api/orders/{id}/cancel` — cancel an order

`200` with the cancelled order. `Pending` and `Confirmed` orders can be cancelled. `Shipped` and `Delivered` orders
answer `409 order.not_cancellable`. Cancelling an already cancelled order returns `200` with it unchanged.

### Beyond the brief

- `GET /api/products`: the catalog (id, name, price, stock, active).
- `POST /api/dev/token`: Development only. Body `{"customerId":"CUST-1001"}` or `{"role":"admin"}`; returns
  `{ accessToken, tokenType, expiresIn }`, valid for one hour.
- `GET /health/live`, `GET /health/ready`: anonymous health checks (process; database), rate-limited per client
  address.

## Status codes and error codes

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | Validation failed; see `errors` |
| 400 | `request.malformed` | Body is not valid JSON, or a field has the wrong type |
| 401 | — | Missing, expired or invalid token |
| 403 | `order.customer_mismatch` | Creating an order for another customer |
| 403 | `order.list_forbidden` | Listing another customer's orders |
| 404 | `order.not_found` | Unknown order, or another customer's |
| 409 | `stock.insufficient` | A quantity exceeds the available stock |
| 409 | `order.not_cancellable` | The order is Shipped or Delivered |
| 409 | `idempotency.concurrent_request` | Same key processed at the same time |
| 409 | `request.concurrent_update` | The order kept changing under three retries; retry the request |
| 413 | `request.too_large` | Body over the configured limit (`RequestLimits:MaxBodyBytes`, 100 KB by default) |
| 422 | `product.not_found` | Unknown product codes (all listed in `detail`) |
| 422 | `product.unavailable` | Inactive products |
| 422 | `idempotency.key_reused` | Key reused with a different body |
| 429 | `request.rate_limited` | Per-caller limit reached; see `Retry-After` |
| 500 | `server.error` | Unexpected failure; details are only in the server log, under `traceId` |

**400, 409 or 422?** The choice follows what the client should do next:
- **400:** the request itself is malformed; fix it.
- **422:** the request is well-formed but refers to something that cannot be ordered; change it.
- **409:** the request is valid but conflicts with the current state of a resource (stock, order status, a
  concurrent request); the same request may succeed later.
