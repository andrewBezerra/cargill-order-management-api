# 0005 — Required `Idempotency-Key`, stored with the order

**Context.** "Repeated requests must not create duplicate orders." Clients retry on timeouts and network errors, so
the same order can arrive twice. The order itself cannot tell a retry from a second, intended order with the same
items.

**Decision.**
- `POST /api/orders` **requires** an `Idempotency-Key` header, following the IETF *Idempotency-Key HTTP header* draft
  and the convention used by Stripe and others.
- The first successful outcome is stored with the order, in the same save, under the primary key `(customer_id, key)`.
  The record holds a SHA-256 of the canonical body and the response. The full behaviour (replay, reuse with a
  different body, concurrent requests, failures, expiry) is listed in [api.md](../api.md#post-apiorders--create-an-order).
- Keys expire after 24 hours, and the worker deletes expired ones every 15 minutes. Both are configurable
  (`Idempotency:KeyLifetime`, `Idempotency:CleanupInterval`).

**Alternatives.**
- **An optional key:** without it, duplicates are possible again.
- **Deduplicating by content within a time window:** it would block legitimate identical orders, and it guesses
  intent instead of being told.

**Consequences.**
- A retry is exactly safe, and the race is settled by the database, not by application timing.
- Clients must generate a key per order. The brief's example shows only the body, so the README and Swagger show the
  header next to it.
