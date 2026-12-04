# Integration event listeners

The shared integration harness can await typed notifications actually received
over an authenticated SignalR connection. This observes client delivery, not
just a server-side send attempt or domain-event publication.

## Contents

- [Connecting a Character listener](#connecting-a-character-listener)
- [Awaiting Character creation](#awaiting-character-creation)
- [Observation semantics](#observation-semantics)
- [Transport and lifecycle](#transport-and-lifecycle)
- [Milestones and future adapters](#milestones-and-future-adapters)

## Connecting a Character listener

Use the shared host with real authentication and a browser obtained from its
`CreateBrowserClient()` or the existing Identity driver's `SignIn()`. Register
the assembly containing `CharacterNotificationsDriver` through
`WithDriverAssemblies`, alongside the existing Identity driver setup.
The [focused listener tests](../../src/tests/integration/Starlights.Integration.Harness.Tests/ClientEventListenerTests.cs)
show a complete isolated host, account and registration setup.

The following fragment assumes an initialized `host`, signed-in `owner`,
known `characterId` and `expectedRevision`, and a `submitAndAssertEdit` delegate
that submits the real HTTP edit and checks its immediate response:

```csharp
await using var notifications = await host
    .GetDriver<CharacterNotificationsDriver>()
    .ListenAsync(owner);

await submitAndAssertEdit();

var received = await notifications.EnsureObservationAsync<CharacterChangedNotification>(
    item => item.CharacterId == characterId
        && item.Revision == expectedRevision
        && item.Status == CharacterChangeStatus.Ready,
    count: 1,
    cancellationToken: host.CancellationToken);
```

The driver and typed payloads are in
`Starlights.Integration.Drivers.Characters.Notifications`.
Host extensions are in `Starlights.Integration.Extensions`.
Connection setup completes the SignalR handshake before returning.
Notifications are buffered immediately, so awaiting after the HTTP response
does not miss a notification received while the request was processing.

The default `ListenAsync(owner)` captures both supported Character notification
types on one connection: `CharacterCreatedNotification` and
`CharacterChangedNotification`. Both callbacks are registered before the
connection starts, not when a typed wait first runs. This means all supported
Character client notifications, not unknown SignalR methods or domain events.

For an intentionally single-type subscription, use the generic driver method:

```csharp
await using var creations = await host
    .GetDriver<CharacterNotificationsDriver>()
    .ListenAsync<CharacterCreatedNotification>(owner);

var received = await creations.EnsureObservationAsync(
    item => item.CharacterId == characterId,
    cancellationToken: host.CancellationToken);
```

Unsupported types passed to the generic Character driver method are rejected
before connecting. The single-type listener retains its typed `Received`
snapshot and non-generic observation method.

## Awaiting Character creation

Use the separate creation subscription before posting a Ruleset-bound creation
request. With the same initialized `host` and signed-in `owner`:

```csharp
await using var creations = await host
    .GetDriver<CharacterNotificationsDriver>()
    .ListenAsync(owner);

using var response = await host.GetDriver<IdentityDriver>()
    .Write(owner, "/api/characters", request);
response.EnsureSuccessStatusCode();
var created = await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(
    host.CancellationToken)
    ?? throw new InvalidOperationException("Missing Character creation response.");

await creations.EnsureObservationAsync<CharacterCreatedNotification>(
    item => item.CharacterId == created.Id,
    cancellationToken: host.CancellationToken);
```

Here `request` is a valid `CreateCharacterRequest` with an offered Ruleset and
exact content selection. The request and response types are in
`Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter`;
`ReadFromJsonAsync` is in `System.Net.Http.Json`.
Read back the saved Character over HTTP afterward to assert the intended state.
The [creation test](../../src/modules/characters/Modules.Characters.Integration.Tests/RefactoredCompleteFighterSheetIntegrationTests.cs)
demonstrates this flow.

The SignalR method is `CharacterCreated`; its wire payload contains only
`characterId`, exposed as `CharacterCreatedNotification.CharacterId`.
It is sent after the initial Ruleset-bound Character state commits and only
to the authenticated owner's group. Rejected requests and failed persistence
calls do not publish it. Expected I/O, cancellation and disposed-transport
failures are logged without failing an already committed creation; unexpected
programming errors remain explicit. Disconnected clients have no delivery or
replay guarantee.

This notification is distinct from the existing domain `CharacterCreatedEvent`.
It does not promise that downstream handlers finished or that a calculated
sheet is ready. The retained legacy creation path has no new notification
contract. See the [creation behavior](../specifications/BEHAVIOR.md#f011-create-list-and-reopen-a-character).

## Observation semantics

- `EnsureObservationAsync` waits for **at least** `count` matching events and
  returns the first `count` matches in capture order. It does not assert an
  exact total or deduplicate repeated messages.
- Predicates can match Character identity, exact revision, status or their
  combination. Correlate revisions so an earlier edit cannot satisfy a later
  operation's wait.
- Concurrent observations, including waits for different types, are independent
  and non-consuming. Later typed waits can match already buffered messages.
- On the default listener, `Received` returns an immutable snapshot of all
  messages in receipt order; `GetReceived<T>()` returns a typed snapshot.
  `ClearInvocations()` starts a new window; it rejects clearing while a wait
  of any type is active. Clear before the next action, not after triggering it.
- The default wait timeout is thirty seconds. Pass `timeout` to override it.
  Caller cancellation and the host's test cancellation also bound the wait.
  Timeouts report the event type and matched, expected and received counts.
- The shared buffer holds up to 10,000 total events across all subscribed
  types. Overflow, a malformed payload for any subscribed type, and connection
  loss fault the whole listener and wake every pending typed wait rather than
  silently discarding notifications. A faulted listener cannot be reused.
- Receive logs contain event type and count, not arbitrary event payloads,
  cookies or antiforgery tokens.

## Transport and lifecycle

The host's generic `ListenAsync<T>(browser, hubPath, eventName)` opens a typed
subscription for other notification contracts. Its
`ListenAsync(browser, hubPath, subscriptions)` overload registers several
contracts on one connection, using explicit
`SignalREventSubscription.For<T>(eventName)` mappings. Empty subscriptions,
duplicate method names (case-insensitive) and repeated payload types are
rejected before connecting. The Character driver owns its hub path, names and
schemas; the generic harness does not depend on Character notification types.

The adapter uses the official .NET SignalR client with Long Polling through
the supplied browser's HTTP transport. This works with the in-process test
server while preserving real cookies and antiforgery validation. Only browser
clients created by the same host are accepted. Redirects are disabled on those
clients, and notification destinations are checked against the host's original
origin before any token fetch or forwarding.

Each listener owns its connection but not its browser. Dispose listeners before
their browsers and host, including on test failure. There is no automatic
reconnection or replay: a delivery gap is a test-observable failure, not proof
that missed notifications were received.

## Milestones and future adapters

`CharacterChangedNotification` contains only `CharacterId`, `Revision` and
`Status`. Its statuses are `Pending`, `Ready` and `Failed`. `Ready` describes
completion of the calculation workflow without a captured calculation failure;
it does not establish Build Completion or Sheet Readiness.

After observing the relevant milestone, read the current state over HTTP and
assert the intended outcome. A received notification is not proof of every
downstream effect. Creation emits `CharacterCreated`, not an edit-completion
`CharacterChanged` notification; wait only for milestones actually published
by an operation.
See the [event-verification standard](../standards/INTEGRATION-TESTING.md#event-based-verification).

`EventListener` and its `EventListener<T>` single-type view are independent of
SignalR and do not require `IDomainEvent`.
Domain-event and integration-event adapters, migration of the existing
`EventObserverCollection`, and Reqnroll bindings are deferred. Scenario-scoped
Reqnroll drivers can later own this same listener lifecycle without duplicating
transport or observation mechanics.
