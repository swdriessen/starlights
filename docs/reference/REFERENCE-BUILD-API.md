# Character build API and reliable edits

## Contents

- [Content bindings](#content-bindings)
- [HTTP entry points](#http-entry-points)
  - [Shared build actions](#shared-build-actions)
  - [DND advancement actions](#dnd-advancement-actions)
- [Reliable shared edits](#reliable-shared-edits)
  - [Ability generation](#ability-generation)
  - [Notifications](#notifications)
- [Isolated browser fixture](#isolated-browser-fixture)

This is a navigation and client-behavior guide, not a fixed-version content
specification or a replacement for the API schema. Use the running backend's
`/openapi/v1.json` document and Scalar UI for request bodies and response types.
See the [OpenAPI generation workflow](../../README.md#frontend-dependencies)
for regenerating the TypeScript contracts and DND runtime schema.

The [roadmap](../ROADMAP.md#current-status) owns delivery and acceptance status.
The [behavior examples](../specifications/BEHAVIOR.md) and
[content contracts](../specifications/CONTENT-AND-COMPUTATION.md) define intended
mechanics; an endpoint's presence does not establish full release support.

## Content bindings

Query `GET /api/characters/rulesets` for creation options rather than hard-coding
one pack version or assuming only one Character Element exists. Creation saves
the selected Ruleset and exact content binding. Reopening does not silently
substitute newer content.

The [content catalog](../../src/modules/characters/Modules.Characters/Building/CharacterContentCatalog.cs)
retains exact available bindings and selects the newest semantic version per
Ruleset, pack and Character Element for its creation options. Support depends
on the saved binding and the requested operation. Missing pinned content,
unsupported builds and unavailable capabilities produce explicit errors,
not an automatic upgrade.

## HTTP entry points

Character endpoints require authentication and enforce ownership. Mutating
requests also require the standard antiforgery header; the
[Identity HTTP examples](../../src/apps/Starlights.Application/Identity.http)
show token and session setup.

The [Character endpoints](../../src/modules/characters/Modules.Characters.Endpoints/CharacterEndpoints.cs)
provide creation, collection, reopen and creation-option APIs at
`/api/characters`, `/api/characters/{characterId}` and
`/api/characters/rulesets`.

The [Service Defaults telemetry configuration](../../src/aspire/Starlights.ServiceDefaults/Extensions.cs)
collects HTTP and relational EF Core command spans. Character creation adds
`Character.Create`, `Character.Initialize` and `Character.Persistence.Create`;
build edits expose mutation, calculation, persistence and response-projection
phases. Database spans use the fixed name `Database.Command` and omit SQL,
parameters and database location attributes. Command durations cover execution,
not full result enumeration or EF materialization. The raw snapshot query,
which bypasses EF command instrumentation, has its own client span
`Character.Persistence.ReadSnapshot`, including result reading and cleanup.
OTLP export is enabled when
`OTEL_EXPORTER_OTLP_ENDPOINT` is configured, including through Aspire.

The [refactored Fighter tests](../../src/modules/characters/Modules.Characters.Integration.Tests/RefactoredCompleteFighterSheetIntegrationTests.cs)
enable the harness console activity processor, which prints safe operation
labels, trace/span/parent identifiers, durations and statuses. Separate
`[TIMING]` entries measure fixture setup, the Demo2 body and cleanup, including
work outside the application telemetry provider lifetime. The
[test telemetry environment](./PERFORMANCE-INVESTIGATIONS.md#integration-test-output)
owns console, metrics, EF instrumentation and Aspire controls through
`.WithTelemetryEnvironment(telemetry => ...)`. Demo2 explicitly enables
production EF instrumentation and opts into `.WithAspireDashboard()` on that
telemetry builder, which enables OTLP export to `http://localhost:4317`
over gRPC for that host, without changing process environment variables. Any
nonempty signal-specific OTLP endpoint or protocol environment variable must
be removed before using this opt-in; otherwise host creation fails. The
dashboard must be running to receive telemetry; export is asynchronous and
best effort. Serilog's separate sink retains its own configuration. Demo2
exercises API requests with SQLite, not frontend propagation or SQL Server.

Start the standalone dashboard with Docker, or run the **Start Aspire Dashboard
(Docker)** task in [tasks.json](../../.vscode/tasks.json):

```powershell
docker run --rm -it --name aspire-dashboard -p 127.0.0.1:18888:18888 -p 127.0.0.1:4317:18889 -p 127.0.0.1:4318:18890 -e DASHBOARD__FRONTEND__AUTHMODE=Unsecured -e DASHBOARD__OTLP__AUTHMODE=Unsecured mcr.microsoft.com/aspire/dashboard:latest
```

Open `http://localhost:18888` and stop the container with Ctrl+C. This
configuration disables dashboard and OTLP authentication and binds the ports
to the local machine; use it only in a trusted local environment.

### Shared build actions

Under `/api/characters/{characterId}`, the
[shared build endpoints](../../src/modules/characters/Modules.Characters.Endpoints/Building/CharacterBuildEndpoints.cs)
register:

| Method | Suffix | Purpose |
| ------ | ------ | ------- |
| GET | `/build` | Authoritative shared build snapshot, revision and calculation status |
| POST | `/choices` | Selection answers |
| POST | `/navigation`, `/details` | Saved build stage and personal details |
| POST | `/sources`, `/character-options` | Source filtering and offered Character Option overrides |
| POST | `/ability-scores`, `/ability-generation` | Ability inputs and generation method |
| POST | `/equipment-claims`, `/equipment` | Starting-package acquisition and supported equipment allocation |
| POST | `/name` | Character name |

[`CharacterBuild.http`](../../src/modules/characters/Modules.Characters.Endpoints/CharacterBuild.http)
contains request examples. The published schema supplies the complete bodies.

### DND advancement actions

Under `/api/characters/{characterId}/advancement`, the DND module registers
separate capability-specific contracts:

| Method | Suffix | Contract area |
| ------ | ------ | ------------- |
| GET | `/build` | DND envelope containing the shared build and DND results |
| GET | `/options` | Revision- and content-qualified advancement options |
| POST | (none), `/ability-increases` | Fighter level and selected feat numeric edits |
| POST | `/wield`, `/wield/clear-intent` | Weapon hand allocation and retained-intent clearing |
| POST | `/gains`, `/gains/preview` | Direct or previewed Hit Point gains |
| POST | `/gains/corrections`, `/gains/corrections/preview` | Direct or previewed gain corrections |
| POST | `/operations/{operationId}/confirm`, `/operations/{operationId}/cancel` | Saved preview lifecycle |

See the [build and advancement endpoints](../../src/rulesets/Starlights.RuleSets.DND5E5.Endpoints/Advancement/DndF05BuildEndpoints.cs),
[options endpoint](../../src/rulesets/Starlights.RuleSets.DND5E5.Endpoints/Advancement/AdvancementOptionsEndpoints.cs)
and [Hit Point endpoints](../../src/rulesets/Starlights.RuleSets.DND5E5.Endpoints/Advancement/DndHitPointEndpoints.cs).
These actions have their own request and response types, including exact
expected-content bindings where declared; do not treat them as interchangeable
shared edits. In particular, a saved preview is not an accepted Character edit.

DND envelope fields vary by exact content pin and calculation status. Clients
must validate both the generated schema and conditional response rules; see
the [Truesight compatibility contract](../../src/frontend/packages/api-client/TRUESIGHT-COMPATIBILITY.md)
and [runtime validator](../../src/frontend/apps/builder-app/src/features/characters/dnd-envelope.ts).

## Reliable shared edits

Each shared POST action requires a nonempty `operationId` and a numeric
`expectedRevision`. Invalid input returns **400** without accepting changed
facts. A stale revision or operation-ID payload mismatch returns **409**.
Absent or other-owner Characters return **404**. Other **409** responses can
identify missing content, unsupported builds or unavailable dependencies;
inspect the problem code rather than treating every conflict as a stale edit.

Accepted facts, the incremented concurrency-checked revision and pending
operation receipt commit together. Calculation then continues independently
of request cancellation. A completed action normally returns **200** with the
latest authoritative snapshot. Pending or failed snapshots have no calculated
sheet; accepted facts remain durable even when calculation fails.

Retries reuse the original operation ID, expected revision and semantic payload.
A successful replay returns the latest snapshot plus `acceptedRevision`, the
original accepted revision, not a later remote edit. Use that receipt to
reconcile queued local edits. See the
[shared edit workflow](../../src/modules/characters/Modules.Characters.Endpoints/Building/CharacterBuildWorkflows.cs)
and [client integration](../../src/frontend/apps/builder-app/src/features/characters/character-build-api.ts).

Sheets are rebuildable results, not the saved facts. An older calculation must
not replace a newer revision's result. Startup marks interrupted pending
calculations failed while retaining accepted facts; another revision-checked
edit can recalculate them.

### Ability generation

The shared `ability-generation` action takes `method`, `reroll` and
`confirmReplacement` alongside the revision and operation ID; see its
[request type](../../src/modules/characters/Modules.Characters.Endpoints/Building/ChangeCharacterAbilityGenerationRequest.cs).
Use `ability-scores` to submit the input map for the saved method. Application
dice are generated by the server, not supplied by the caller.

The [ability-generation behavior examples](../specifications/BEHAVIOR.md#choose-an-ability-score-generation-method)
define confirmation, initial allocation, retained rolls, input validation and
fallback requirements without duplicating their game rules here.

### Notifications

`/api/characters/notifications` is an authenticated SignalR hub. Server-assigned
groups derive exclusively from trusted current-user identity; no client group
or owner commands exist. `CharacterChanged` carries only
`{ characterId, revision, status }`; HTTP remains authoritative. Negotiation and
transport POSTs require the standard antiforgery header.

## Isolated browser fixture

Set `STARLIGHTS_BROWSER_FIXTURE_DIRECTORY` to a new descendant directory such as
`.agent-work\browser-fixture`, `STARLIGHTS_BROWSER_FIXTURE_PORT`,
`STARLIGHTS_BROWSER_FIXTURE_USERNAME`, and `STARLIGHTS_BROWSER_FIXTURE_PASSWORD`
in the process environment. Credentials are not command arguments or files.

```powershell
dotnet test --project src\modules\characters\Modules.Characters.Integration.Tests\Modules.Characters.Integration.Tests.csproj --filter "FullyQualifiedName~RunIsolatedBrowserFixture"
```

The opt-in test starts Kestrel at `http://localhost:<port>` with isolated SQLite
Character, Identity and file-metadata databases. It exports `openapi.json` and
creates a `ready` sentinel after successful HTTP readiness. Create the `stop`
sentinel in that same directory to end it. Normal test runs skip the fixture.
Restart with the same directory and username to reuse the existing account,
Character facts, sessions and protection keys. Startup removes stale `ready`
and `stop` sentinels before initialization; it writes a fresh `ready` only after
successful HTTP and antiforgery checks. An existing username is looked up with
the scoped Identity `UserManager` and is not recreated, renamed, re-enabled or
assigned a new password/security stamp. The password environment variable
remains required for creating a missing account, but does not reset an existing
account; use its original credentials when signing in again. Stop the previous
fixture before restarting in its directory.
The fixture neither migrates shared SQL nor creates containers. Blob upload
verification requires a separately isolated blob service; this Character fixture
does not provide one.
