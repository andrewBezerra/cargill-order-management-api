# 0002 — CQRS in code, with our own handler interfaces and dispatcher

**Context.** The brief asks for "CQRS and when it is appropriate". Writes enforce rules on an aggregate. Reads only
shape data for a response. MediatR, the usual dispatcher, has required a commercial licence since v13.

**Decision.**
- **Commands:** `ICommand<T>` with an `ICommandHandler<,>`. They load the aggregate, apply the rules and commit once.
- **Queries:** `IQuery<T>` with an `IQueryHandler<,>`. They read through read stores that project with `AsNoTracking`
  and never load aggregates.
- **Decorators:** logging and validation wrap every handler, registered with Scrutor.
- **Dispatcher:** a small `CommandDispatcher` runs each command in its own DI scope (see [0003](0003-single-savechanges-per-command.md)).
- **One database:** there is no separate read model.

**When CQRS is appropriate, and how far it goes here.**
- *Separating command and query code paths* pays for itself almost always: queries stay fast and simple, commands
  stay rule-focused.
- *Separating the storage* (a read model, projections or a replica) is appropriate when reads and writes scale or
  shape very differently. Here they do not, and it would introduce eventual consistency. A customer could create an
  order and not see it in the list, for no benefit.

Keeping the split in code leaves that door open: only the read stores would change.

**Consequences.** No licence question, and the mechanics stay visible: two interfaces, two decorators and a
dispatcher, each a few dozen lines. Each use case still needs a handler class, a little more code than a mediator
library would ask.
