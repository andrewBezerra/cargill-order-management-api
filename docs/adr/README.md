# Architecture decision records

Each record states one decision: its context, what was decided, and what it costs. Status is *Accepted* unless noted.

| # | Decision |
|---|---|
| [0001](0001-clean-architecture.md) | Clean Architecture with the dependency rule enforced by tests |
| [0002](0002-cqrs-without-a-mediator-library.md) | CQRS in code, with our own handler interfaces and dispatcher |
| [0003](0003-single-savechanges-per-command.md) | One `SaveChanges` per command; optimistic concurrency with retry in a fresh scope |
| [0004](0004-outbox-and-messaging.md) | Transactional outbox and PostgreSQL queue with Wolverine; separate worker |
| [0005](0005-idempotency-key.md) | Required `Idempotency-Key`, stored with the order |
| [0006](0006-stock-validated-not-reserved.md) | Stock is validated, not reserved |
| [0007](0007-authentication-and-authorization.md) | JWT bearer with owner-or-admin authorization |
| [0008](0008-testing-strategy.md) | Testing strategy: real PostgreSQL, architecture rules, contract snapshot, mutation testing |
