# 0001 — Clean Architecture with the dependency rule enforced by tests

**Context.** The brief asks for separation of concerns, SOLID and "Clean Architecture or an equivalent modular
architecture". The domain is small, but it has real rules: pricing, the status lifecycle, idempotency and
authorization. It also has two delivery mechanisms: HTTP and messages.

**Decision.** Five projects:
- **Domain:** no dependencies;
- **Application:** use cases and ports;
- **Infrastructure:** EF Core, Wolverine;
- **Api** and **Worker:** composition roots.

Inside Application, code is grouped by use case (`Orders/CreateOrder`, `Orders/CancelOrder`…), not by technical type.
`tests/OrderManagement.ArchitectureTests` checks assembly references and type-level rules on every build, for example
"endpoints do not use persistence types".

**Consequences.**
- The core is testable without a database: 122 unit tests run in a few seconds.
- The API and the worker reuse the same use cases.
- A wrong dependency fails a test instead of surviving review.
- The cost is more projects and indirection than a single-project API would need. For a service this size it is a
  deliberate demonstration, and the layering stays shallow: no generic repository, no mapping library.
