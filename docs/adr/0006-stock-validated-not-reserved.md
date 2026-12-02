# 0006 — Stock is validated, not reserved

**Context.** "Stock availability must be validated before order creation." The catalog, stock included, is owned
outside this service.

**Decision.** Creating an order checks each quantity against the product's available stock and rejects the order with
`409 stock.insufficient` when it is short. Orders do not decrement stock.

**Consequences.**
- The check is accurate against the catalog figure, but concurrent orders for the last unit can both succeed, and
  the figure does not move as orders are placed. This limitation is documented and pinned by a test.
- The reservation design, with an atomic conditional `UPDATE` in a fixed lock order, release on cancel and optional
  expiring reservations, is described in [assumptions and trade-offs](../assumptions-and-tradeoffs.md#stock).

**Status.** Accepted for this scope. It is the first decision to revisit if this service becomes the owner of stock.
