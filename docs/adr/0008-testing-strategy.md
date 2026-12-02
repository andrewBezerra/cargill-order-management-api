# 0008 — Testing strategy

**Context.** The behaviours most likely to break are not pure logic, but behaviours that depend on the database and
the runtime:
- concurrency (`xmin`, unique keys);
- serialization (the contract's `150.00` and `Z` timestamps);
- authorization through the HTTP pipeline;
- delivery through the outbox and the queue.

In-memory databases do not reproduce any of these.

**Decision.** A pyramid, with real infrastructure where it matters:

| Layer | Tool | Focus |
|---|---|---|
| Domain unit tests | xUnit v3, Shouldly | Lifecycle, totals, invariants, boundaries |
| Application unit tests | In-memory fakes for the ports | Use-case rules: idempotency, pricing, stock, authorization, dispatcher retries |
| Integration tests | `WebApplicationFactory` + **PostgreSQL 16 in Testcontainers** | The brief's example on the raw JSON, every status/error code, IDOR, concurrency races, outbox, API + worker end to end |
| Architecture tests | Reflection + ArchUnitNET | Dependency rule and design conventions |
| Contract test | Versioned OpenAPI snapshot | Any contract change appears as a reviewable diff |
| Mutation testing | Stryker.NET (MTP runner) | That the tests would catch real defects, not just execute lines |

Each test class gets its own database on one shared container, so the classes run in parallel without interfering.
Tests use unique customer ids instead of cleaning up.

**Choices of tools.**
- **FluentAssertions and Verify:** both now require paid licences or sponsorship (Verify's build check, SC021). We use
  Shouldly and a small snapshot comparison of our own.
- **NetArchTest:** last released in 2021. We use ArchUnitNET, which is maintained.

**Consequences.** Integration tests need Docker or Podman, and they take about 45 s. In exchange, every rule of the brief
is proven against the real database and the real HTTP pipeline.
