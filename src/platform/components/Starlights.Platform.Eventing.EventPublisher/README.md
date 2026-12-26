# Domain Event Handling (scope-per-handler wrapper)

This component publishes domain events in-process. Each registered handler
invocation gets its own DI scope, isolating scoped dependencies such as
`DbContext`. It does not provide a durable queue, replay or transactional delivery.

## What you get

- A wrapper that creates a scope per handler invocation
- DI helpers to register handlers via the wrapper (single or assembly scan)
- A publisher that discovers handlers in a per-event scope and invokes their wrappers

## Wrapper

The implementation is
[`ScopedDomainEventHandler<TEvent, THandler>`](DomainEventHandlerWrapper.cs),
in the `Starlights.Platform.Eventing.EventPublisher` namespace. It resolves
the concrete handler from a new scope for each `HandleAsync` call and disposes
that scope after the call completes.

## Registration

The platform's [event-publisher component](EventPublisherComponent.cs)
registers `IDomainEventPublisher` as scoped. Register handlers using
[the registration extensions](DomainEventHandlerRegistrationExtensions.cs).
For an existing event and handler type:

```csharp
using Starlights.Platform.Eventing.EventPublisher;

services.AddDomainEventHandler<MyEvent, MyEventHandler>();
```

Alternatively, scan an assembly for handlers:

```csharp
services.AddDomainEventHandlersFrom(typeof(MyEventHandler).Assembly);
```

Notes:

- Concrete handlers can be `Scoped` and depend on `DbContext` safely.
- Wrappers are `Singleton`; they open a scope per `HandleAsync` call.
- Use one registration path per handler; registering it twice adds two subscriptions.

## Publisher behavior

[`DomainEventPublisher`](DomainEventPublisher.cs) discovers
`IEnumerable<IDomainEventHandler<TEvent>>` for the event's concrete runtime
type and invokes `HandleAsync` on each wrapper.

```csharp
await publisher.PublishAsync(new MyEvent());
```

- Multiple handlers for a single event are supported.
- Handler tasks for one event are awaited together. The collection overload also
  awaits event publications together; neither overload guarantees handler order.
- An event with no registered handlers completes without handler work.
- Handler failures propagate to the publishing caller; this component does not
  retry them or roll back side effects already completed by other handlers.

## Testing tips

- Mock `IDomainEventHandler<T>` if you want to test the publisher in isolation.
- For integration tests, register real handlers and verify side effects (DB changes, messages, etc.).
