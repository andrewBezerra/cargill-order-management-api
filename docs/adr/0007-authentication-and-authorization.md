# 0007 — JWT bearer with owner-or-admin authorization

**Context.** The brief lists API security, and its contract has customers reaching orders by a sequential id
(`ORD-10001`) and a `customerId`. Without per-owner authorization, anyone could read or cancel anyone's orders by
counting (IDOR).

**Decision.**
- **JWT bearer on every endpoint** through a fallback policy. Issuer, audience, signature, lifetime and the HS256
  algorithm are validated, and inbound claim mapping is off.
- **Customer tokens** carry a `customer_id` claim, and use cases allow access only to that customer's orders.
  **Administrator tokens** (`role=admin`) reach all orders.
- **Reading or cancelling another customer's order is a 404**, so the response does not confirm the order exists.
  Listing another customer's orders is a 403, because the request already names the customer.
- **The body's `customerId`** stays, as the contract has it, and must match the token.
- **Tokens in Development** come from `POST /api/dev/token`, mapped only in Development, with a random signing key per
  start. **Outside Development**, a configured key of at least 32 bytes is required, or startup fails.
- **Rate limiting** applies per token subject (writes 30/min, reads 300/min), and per client address for the token
  endpoint.

**Consequences.**
- Enumeration and IDOR are closed, and the rules are unit-tested in the application layer.
- Production would validate tokens from an identity provider (its JWKS) instead of a shared key. Only the JWT bearer
  configuration changes.
