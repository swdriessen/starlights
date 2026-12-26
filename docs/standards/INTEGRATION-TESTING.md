# Integration testing standard

## Contents

- [Shared harness and prerequisites](#shared-harness-and-prerequisites)
- [Reusable user journeys](#reusable-user-journeys)
- [Event-based verification](#event-based-verification)
- [Handoff and review](#handoff-and-review)

These requirements apply when designing, adding, changing or reviewing integration
tests. Existing deviations are migration work, not precedent.
This standard defines the required direction for the rewrite, not a claim that the
existing harness or suites already satisfy it.

Before the first release, also apply
[prototyping policy](../development/PROTOTYPING.md) for scope, compatibility and proportionate
verification.

## Shared harness and prerequisites

- **Placement:** Put application integration tests in
  [Starlights.Integration.Tests](../../src/tests/integration/Starlights.Integration.Tests).
  Do not add integration tests to module or other test projects; existing ones,
  such as `Modules.Characters.Integration.Tests`, are migration inputs. Keep
  harness and driver infrastructure tests in `Starlights.Integration.Harness.Tests`
  and Reqnroll scenarios in `Integration.Acceptance.Tests`, using the same
  harness and drivers.
- **Build independence:** The integration harness must not directly or transitively
  require a frontend JavaScript project, generated frontend `dist` directory or
  frontend build as a metadata or reference output. Backend and AppHost
  project references may remain when the harness starts the application; JavaScript
  applications remain runtime resources owned by AppHost. Browser journeys may
  require Node and installed frontend dependencies when they execute, but API and
  backend integration builds must remain possible without frontend build artifacts.
- **Base class and host:** Derive test classes from the harness
  [IntegrationTestBase](../../src/testing/harness/Starlights.Integration.Harness/IntegrationTestBase.cs)
  hierarchy: `NewIntegrationTestBase` for in-process host tests and
  `BrowserIntegrationTestBase` for browser journeys. Configure the host in
  `ConfigureIntegrationHost` and reach the application only through the
  [IIntegrationHost](../../src/testing/harness/Starlights.Integration.Harness/IIntegrationHost.cs)
  the base class provides as `Host`. Do not create web application factories,
  host builders, `HttpClient` instances or service providers in a test. If no
  base class fits, extend the hierarchy in the harness rather than managing the
  host lifetime in the test.
- **Drivers first:** Perform application operations through drivers obtained
  with `Host.GetDriver<T>()`. When a needed operation is missing, add or extend
  a driver in the matching `Integration.Drivers.*` project instead of writing
  HTTP calls or setup code in the test. Send raw requests from a test only for
  the transport cases described under [reusable user journeys](#reusable-user-journeys).
  See `CharacterCreationTests` in the integration tests project for an example.
- Application integration tests must use
  [Starlights.Integration.Harness](../../src/testing/harness/Starlights.Integration.Harness)
  as their common hosting and lifecycle foundation. Extend its
  [IntegrationHost](../../src/testing/harness/Starlights.Integration.Harness/IntegrationHost.cs)
  and builder rather than introducing independent application factories,
  host builders or per-suite authentication and storage infrastructure.
- Improve the harness before moving dependent tests onto it. Establish the
  required isolated storage, real-cookie and anonymous clients, independent
  owner sessions, bounded event observation, and asynchronous cleanup first.
  Propose and verify only the capabilities needed by the affected journeys;
  shared-contract changes follow the
  [architecture review gate](./ARCHITECTURE.md#independent-architecture-review).
  If a prerequisite cannot be delivered within the assignment, report it as
  blocked and obtain a scoped prerequisite assignment rather than bypassing
  the harness requirement.
- Existing standalone factories are migration inputs, not templates for new
  suites. Migrate deliberately while preserving their behavioral assertions;
  unrelated work does not authorize a wholesale test rewrite or re-enabling
  retired scenarios. Identify remaining nonconforming coverage explicitly.
- Focused persistence/provider tests may use shared storage fixtures without
  starting an HTTP host. Pure domain unit tests need no host. Browser journeys
  retain real HTTP/browser behavior through a shared hosting seam; they are
  not replaced by in-process API checks.
- **Test budget:** Integration and acceptance tests share a default budget of
  120 seconds, defined once as `TestConstants.Timeout` in the harness and used
  as the default `IntegrationHostOptions.TestTimeout`,   which counts from first use
    of the host's test context. A test with a `[Timeout]` attribute uses `TestConstants.Timeout`.
  The earlier 30-second default suited tests that did less; under the
  method-level parallel suite, ordinary tests exceeded it. At 120 seconds, a
  test that hits the default usually tests or does too much: split it or
  reduce its work rather than raising its budget. A specific long-running
  test may declare a longer budget, such as 300 seconds, by setting
  `IntegrationHostOptions.TestTimeout` (the `testTimeout` argument of
  `WithTestContext`, or `ConfigureOptions` in `ConfigureIntegrationHost`) and
  any matching `[Timeout]`, with a code comment that states the reason. Tests
  of timeout or cancellation behavior may use shorter budgets. Unit-test
  timeouts are outside this rule.
- Explicitly isolate every participating database, file store, account/session
  and event buffer, and assign cleanup ownership. Use relational storage for
  persistence behavior and SQL Server for provider-specific constraints,
  concurrency and migration guarantees. Report provider checks that were not
  executed separately from passing tests. Dispose a host before deleting its
  storage. Host disposal waits, within the harness's bounded
  `HostOptions.ShutdownTimeout` (seconds, not milliseconds), for hosted
  services such as the domain-event poller to stop and close their database
  files; do not shorten it, because an abandoned service keeps its files open
  while the environment deletes them.

## Reusable user journeys

- Before adding setup or HTTP helpers, inspect the harness and
  [existing driver projects](../../src/tests/integration). Reuse or modernize
  applicable behavior; keep obsolete endpoints and event assumptions retired.
- For edit and advancement scenarios, establish a valid current-binding
  Character from an intentional preset fixture, then exercise the requested
  operation. Do not replay an unrelated full build merely to reach a later
  level or state. Load fixtures through test setup; this does not add a
  user-facing Character import feature.
- Use real, representative Ruleset content as input to behavior journeys, but
  assert the behavior under test rather than testing each content entry through
  integration tests. Validate content structure and supported declarations at
  their appropriate parser/contract boundaries.
- Keep one authoritative current official SRD JSON source separate from
  test-only homebrew data. Put tailored behavior declarations in a
  DND5E5-owned test Content Pack and combine it with the official pack only
  when the scenario needs that interaction and the selected Ruleset/content
  contracts allow it. Do not add synthetic entries to the official SRD pack.
- Put shared host, session, antiforgery, storage and observation mechanics in
  the harness. Keep Character-specific operations and content fixtures in
  focused drivers/fixtures outside the harness core.
- Provide reusable operations for frequent actions: create a Character, read
  its current build, submit an edit and reopen it. Return explicit identifiers,
  revisions and results so a test can compose several Characters and owners
  without relying on an implicit "last created" object.
- Happy-path drivers must validate prerequisites needed by the next action and
  report actionable failures. For Character creation, require HTTP 201 and a
  nonempty, deserializable Character ID; include the status and response body
  when the status is unexpected. Dispose responses owned by the driver.
- Keep transport operations available for invalid input, anonymous access,
  missing tokens, conflicts and failures. A happy-path convenience driver may
  assert its prerequisites, but must not prevent tests from inspecting raw
  status codes, problem details or intentionally incomplete states.
- A raw creation operation may reuse normal antiforgery handling, but must return
  the unvalidated response for the caller to inspect and dispose. Tests that
  exercise missing or invalid tokens must be able to send requests directly.
  Keep raw and happy-path operations together until a separate endpoint driver
  has a demonstrated responsibility or reuse.
- Use the harness-owned browser write helper for normal JSON POSTs from new
  drivers. It owns per-browser antiforgery token caching and invalidation,
  returns caller-owned responses, and uses the integration test cancellation
  token. Identity sign-in invalidates its browser's cached token after success;
  other drivers must not depend on Identity for transport.
- Provide explicit target Character IDs for driver operations. Convenience
  overloads may omit the ID and use the latest successfully created Character
  from the shared driver context; they must fail clearly before I/O when no
  Character has been created. Use explicit-ID overloads for multi-Character work;
  those overloads must not depend on or change the remembered target. Drivers may maintain
  strongly typed, host-scoped `IDriverContext` state after validating a successful
  operation. BDD hosts must scope that context to one scenario and share the same
  instance with its steps. A remembered ID does not select an owner session;
  steps must pass the intended browser explicitly, including in multi-owner scenarios.
- The happy-path creation operation returns after validating the response;
  it does not wait for an event. Tests that need an event must establish
  observation before creation and verify its own milestone.
- Keep scenario-specific expectations visible in tests. Share meaningful
  actions rather than copying long journeys or hiding every assertion inside
  drivers. Use independently established expected results, not the production
  calculation as its own oracle.
- Split a journey into focused tests that each verify one behavior, following
  [one thing per test](./TESTING.md#meaningful-tests). Use drivers and preset
  fixtures to reach each test's starting state instead of one long test that
  walks every step.

## Event-based verification

Use the event semantics defined in
[architecture standard](./ARCHITECTURE.md#domain-and-integration-events).
For an operation with an event contract:

1. Arrange isolated data and establish observation before triggering the
   operation. Use correlation available in the contract, such as Character
   identity, operation identity and revision, so historical or another
   operation's events cannot satisfy the wait.
2. Invoke the real application operation through its driver/client and assert
   the immediate response, including whether it means accepted or completed.
3. Await the relevant event through the harness with cancellation and a bounded
   timeout. Capture useful correlation and observed-event diagnostics on
   timeout. Use the event whose meaning matches the required milestone;
   a creation or acceptance event does not imply downstream work is complete.
4. Read back through the appropriate public query and assert the resulting
   change. Use a fresh scope/context for focused persistence assertions;
   reopen or restart when durability is part of the requirement. An observed
   event alone is not proof of correct state, a committed write or completed
   subscriber effects.

Exercise relevant rejection, failure, retry and duplicate-delivery behavior
according to the event contract. Check unchanged state and absence of success
publication over the operation's defined completion boundary; avoid arbitrary
sleeps or unbounded waits. For synchronous operations without a relevant event,
verify their direct result and read-back state instead of inventing test-only
production events.

## Handoff and review

Identify the reused harness/driver seams, prerequisite improvements, covered
event milestones and state assertions in the handoff packet. The verifier
checks those choices against this guidance and reports these as findings: an
integration test outside `Starlights.Integration.Tests`, a test that bypasses
the harness base classes or host, and application calls a driver already
covers. It distinguishes remaining migration work from implemented
capabilities. Missing required infrastructure
or unexecuted acceptance remains explicit; documentation is not enforcement
or evidence that the harness has been upgraded.
