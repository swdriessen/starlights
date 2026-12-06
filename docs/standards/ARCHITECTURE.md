# Architecture standard

## Contents

- [Platform and modules](#platform-and-modules)
  - [Selected technology stack](#selected-technology-stack)
  - [Module responsibilities](#module-responsibilities)
- [Design and ownership](#design-and-ownership)
- [Persistence and HTTP boundaries](#persistence-and-http-boundaries)
- [Observability](#observability)
- [Domain and integration events](#domain-and-integration-events)
- [Independent architecture review](#independent-architecture-review)
- [Specialist coordination](#specialist-coordination)

These requirements apply to new and changed architecture, including agent-authored
work. Existing deviations are migration work, not precedent.
The [specification](../specifications/SPECIFICATION.md) and
[content contracts](../specifications/CONTENT-AND-COMPUTATION.md) define
product and domain requirements; this standard defines implementation requirements.

## Platform and modules

Starlights is one modular-monolith application, organized by business capability
with clean architecture and domain projects. Evolve the existing application
in place; module boundaries do not require separate deployments.
The [application architecture contract](../specifications/SPECIFICATION.md#application-architecture)
defines the product constraints. The selected foundations below do not imply
that every retained feature already follows the target.

### Selected technology stack

| Area | Foundation |
| --- | --- |
| Backend | C# and ASP.NET Core on .NET; Minimal APIs are the target HTTP boundary. Retire retained FastEndpoints routes incrementally according to the roadmap. |
| Durable data | Entity Framework Core and SQL Server, with persistence adapting to the domain. |
| Private files | Azure Blob Storage, with Azurite for local development and API-mediated access. |
| Identity | ASP.NET Core Identity, cookie authentication and antiforgery validation for state-changing browser requests. |
| Frontend | React, TypeScript and Vite, with the shared Shadcn-based UI, Tailwind CSS and TanStack Query. |
| API contracts | OpenAPI-generated TypeScript contracts; browser requests use the same-origin `/api` boundary. |
| Local orchestration | Aspire AppHost and Service Defaults, including database/blob-emulator startup and migration workers. |
| Observability | Structured Serilog logging and correlated OpenTelemetry traces. |

Check [global.json](../../global.json), the relevant project files under
[src](../../src/) and the [frontend manifest](../../src/frontend/package.json)
for the actual SDK, dependencies and scripts. Exact versions belong in those
manifests, not a second architecture version list. See the
[local setup instructions](../../README.md#running-locally) for prerequisites
and commands, and the [frontend standard](./FRONTEND.md) for client organization.

### Module responsibilities

| Area | Ownership |
| --- | --- |
| Characters | Character creation, edits and persisted builds, with shared orchestration independent of game-specific mechanics. |
| Elements (retained) | The existing content catalog and initialization routes; evolve these toward the content contracts rather than treating the retained model as the target domain. |
| Identity | Accounts, credentials, authentication and shared access infrastructure. Resource modules own resource-specific authorization. |
| FileManagement | Private file identifiers, ownership, metadata, immutable stored bytes and lifecycle. Consumers own the meaning of file references. |
| Ruleset Core and implementations | Ruleset-neutral contracts in Core; initialization, mechanics, parsers and validation in their owning Ruleset. TEST remains synthetic test support, not a playable Ruleset. |
| Platform and application host | Shared hosting, logging, tracing, data and eventing infrastructure, plus application composition; no game-specific mechanics. |

Modules own their data and expose explicit contracts or domain events.
They must not directly modify another module's tables, even when sharing a SQL
Server instance. Keep identity entities inside Identity; other modules reference
an owner by identifier through the trusted access contract.

## Design and ownership

- Identify each responsibility, its owner, callers, invariants and reasons to
  change before introducing a shared contract, module dependency or Ruleset
  extension point. Keep unrelated behavior from accumulating in an
  orchestrator; a small coordinator may delegate cohesive responsibilities.
- Apply SOLID to actual variation and dependencies. For non-Web API services,
  prefer focused contracts and cohesive implementations over a broad interface,
  a central switch for every new implementation, or an interface, project or
  abstraction for every class. For Web API services, follow the
  [Web API service-layer guidance](../../.agents/skills/dotnet-webapi/SKILL.md#step-6-use-a-service-layer):
  endpoints delegate data access and mapping to services registered through
  interfaces. This service-layer rule does not require interfaces for DTOs,
  value objects or domain entities. File length alone is not a design criterion.
- Keep shared contracts Ruleset-neutral. Ruleset-owned implementations supply
  their own mechanics, validation and initialization through explicit
  contracts. Share behavior only when its meaning and invariants match across
  its consumers; adding content using supported mechanics must not require
  hardcoded generic-core cases.
- Keep domain behavior independent of HTTP, persistence and dependency injection.
  Aggregate roots control mutations and invariants; Ruleset-specific behavior
  stays in its module. Follow domain-first composition and vertical slices.
  Persistence adapts to the domain rather than requiring ORM-driven inheritance.
- Compose Character domain state from explicit typed parts with clear module
  ownership and invariants. The shared Character domain owns its shared facts
  and lifecycle; the selected Ruleset supplies its mechanics through explicit
  contracts. A generic container does not make arbitrary fields supported;
  avoid untyped property bags and a universal D&D-shaped Character model.
- Organize implementation by module and cohesive capability. Within a
  capability, use vertical slices and keep domain, application, transport and
  persistence responsibilities identifiable where they exist. Avoid
  accumulating unrelated types in catch-all folders; folder structure does
  not replace dependency direction.
- Make registration ownership, lifetimes, required dependencies, supported
  declarations and failures explicit. Missing, duplicate or ambiguous
  registrations are errors; registration order must not select a Ruleset
  silently. Runtime plugin discovery is not required.
- Preserve authoritative player intent, exact content bindings and persisted
  data. Trace production entry points and serialization, registration and
  public-contract consumers before restructuring. Separate
  behavior-preserving refactoring from new behavior or contract changes.
- Keep interfaces small enough that callers need not coordinate internal
  parsing, validation and evaluation steps. A shared module can contain
  multiple cohesive internal implementations without exposing each as a
  separate public contract.

## Persistence and HTTP boundaries

- Use explicit EF Core configurations for mapped entities. For schema
  migrations that are in scope, follow the owning module's mapping and
  migration layout. During prototyping, older-schema migration is not a
  prerequisite under the [prototype policy](../development/PROTOTYPING.md#content-and-schema-compatibility).
- Use ASP.NET Core Minimal APIs with request validation, authentication,
  ownership and authorization at the appropriate boundary. Allow anonymous
  access only when specifically required. Migrate retained FastEndpoints
  endpoints according to the roadmap.

## Observability

The target observability design covers frontend user operations, HTTP API
boundaries, application/domain operations and database work with useful metrics
and correlated OpenTelemetry traces/spans. Instrument domain operations at an
appropriate boundary without coupling the domain model to telemetry
infrastructure. Include relevant outcomes and failures; exclude credentials,
private Character content and other sensitive data from logs, metrics and
traces. Prototype measurements establish evidence, not performance budgets;
see the [prototyping policy](../development/PROTOTYPING.md#performance-measurement).

For requests to instrument a flow, the intended outcome is an inspectable
end-to-end timeline for performance analysis and failure diagnosis, not merely
additional log messages:

- Trace the relevant frontend action through its HTTP request, API/application
  work and database commands. Propagate trace context across boundaries so
  parent/child spans explain where elapsed time is spent. Include asynchronous
  work when it participates in the flow, using propagated context or span links
  according to its lifecycle.
- Reuse existing OpenTelemetry instrumentation and module activity sources.
  Add named spans at meaningful operation boundaries, not every method.
  Keep operation names stable; record useful, nonsensitive attributes and
  outcomes separately.
- Use traces for individual executions, duration histograms and outcome counters
  for aggregate trends, and trace-correlated structured logs for significant
  events and diagnostic detail. Add metrics where they answer an identified
  question; keep metric dimensions bounded, excluding per-user, Character and
  operation identifiers.
- Keep application instrumentation available in release builds. Export through
  configured OTLP destinations: the Aspire dashboard during local development
  and the selected telemetry backend after deployment. Configure sampling,
  verbosity and export independently of business behavior.
- Keep test-only setup and cleanup timing separate from application telemetry.
  Measure database fixture creation, host startup, account setup and disposal
  explicitly when investigating test duration. Use monotonic elapsed timing,
  including phases before the application telemetry provider starts or after it
  stops; gaps between ordinary log timestamps are not complete measurements.
- Verify a representative execution produces the expected connected spans,
  durations, outcomes and correlated logs in the configured destination.
  Report the observed flow and any uninstrumented boundaries; source changes
  or registration alone do not prove telemetry is exported. Distinguish cold
  startup and fixture overhead from steady-state application work.

## Domain and integration events

- Design event semantics alongside meaningful operations, including Character
  creation and edits. Identify the domain facts, interested consumers and
  completion milestones in the implementation proposal. Reuse an existing
  contract only when its meaning matches; state explicitly when no event or
  cross-module notification is needed.
- A domain event describes a fact owned by a domain module. The aggregate
  records accepted domain changes without depending on a transport, publisher
  or test harness. Application/infrastructure code owns dispatch.
- A successful state-changing command has an authoritative, inspectable domain
  outcome. Publish events for meaningful domain facts, not automatically for
  every command. A rejected or no-op command must not publish a success-shaped
  change event.
- An integration event is an explicit producer-owned notification contract
  across a module or application boundary, not exposure of an aggregate or
  its internal domain-event types. Map to the smallest required payload and
  preserve module ownership and privacy. In-process delivery can serve a
  modular-monolith boundary; this policy does not require a broker.
- Specify publication relative to persistence, delivery/retry and ordering
  guarantees, duplicate handling, failure visibility and correlation for each
  event contract. Include event identity and Character/operation/revision
  correlation where applicable. A notification claiming committed success
  must not escape a failed transaction; use a transactional outbox or equivalent
  when the required durable delivery guarantee demands it.
- Distinguish accepted, persisted, calculated and downstream-completed
  milestones. Observing an event establishes only its documented milestone,
  not completion of every handler. Consumers must handle duplicates when
  delivery permits them. Preserve the specification's
  [direct asynchronous Character-edit workflow](../specifications/SPECIFICATION.md#application-architecture);
  events complement it rather than making core calculation depend on a
  background event chain or introducing event sourcing.
- The [existing in-process publisher](../../src/platform/components/Starlights.Platform.Eventing.EventPublisher/README.md)
  is not a durable delivery mechanism. Verify its actual semantics before
  reusing it for an integration contract. Make missing infrastructure an
  explicit prerequisite, not an assumed guarantee.
- Verify event-driven outcomes using the
  [shared harness and event-based testing guidance](./INTEGRATION-TESTING.md#event-based-verification).
  Register observers alongside real handlers rather than replacing production
  behavior with mocks; then validate observable state.

## Independent architecture review

Before implementing a change that introduces or modifies a shared contract,
module dependency or Ruleset extension point:

1. Prepare a proposal proportional to the change. For a small, well-understood
   change, a short bullet list in an assigned proposal record is enough. Identify
   the problem, affected responsibilities and boundaries, compatibility risks
   and verification; include registration, dependency direction, alternatives
   and existing code or requirements when relevant. Larger or riskier changes
   need the detail necessary to assess their impact.
2. Obtain an independent review from `starlights-architect` in a separate
   agent execution, or from a human reviewer who did not produce the proposal
   or implement the change. The reviewer returns **approved** or **rejected**,
   with concrete findings and required changes. Identify and preserve the
   reviewed proposal revision in the verdict. For local proposal files, hash
   the frozen proposal before and after review and record its path and SHA-256;
   a changed snapshot or unavailable hash blocks approval. A short proposal
   needs no separate document when recorded in an assigned request record.
3. Address rejection and obtain a new review before implementation. If no
   independent reviewer is available, stop and report the blocker; proceed
   only if the requester explicitly waives the gate.
4. Implement only the approved scope. If the design changes materially,
   obtain another review before implementing the changed design. Report the
   review outcome and verification with the delivery.

5. For risky shared-contract or persistence boundaries, use a targeted probe
   of production callers, persisted shapes and compatibility behavior when
   needed before downstream work depends on them. A probe does not authorize
   a changed design or replace the proposal gate or integrated QA.
6. During integrated QA, the independent reviewer compares the complete
   implementation diff with the approved proposal and reports every changed
   responsibility and public/registration/dependency boundary. New
   responsibilities or paths not covered by the proposal fail QA until the
   proposal is revised and independently re-approved. If the reviewer cannot
   resolve an architecture question, obtain an architect assessment before
   passing QA. Inspect the actual integrated snapshot and exact Git commit/diff,
   including relevant staged, unstaged and untracked paths; implementation
   reports and incremental reviews do not replace this comparison.

The review is a process requirement, not an automated permission boundary.
Use automated architecture checks where they can reliably enforce an agreed
invariant; review remains necessary for responsibilities and domain meaning.

## Specialist coordination

Default to [local workflow](../agentic-workflow/LOCAL-WORKFLOW.md). Local tickets and
reports replace remote issue/PR steps unless the requester explicitly authorizes
remote operations. Coordinate default local Git operations under
[local Git coordination](../agentic-workflow/LOCAL-WORKFLOW.md#local-git-coordination); requester
restrictions and runtime permissions still apply. The review and verification
gates still apply.

For new or ambiguous requirements, the orchestrator or implementer uses
[starlights-specification](../../.agents/skills/starlights-specification/SKILL.md)
and
[specification authoring process](../agentic-workflow/SPECIFICATION-PROCESS.md). Apply its selective
upfront requirements review separately from independent architecture approval.

Use [starlights-orchestrator](../../.github/agents/starlights-orchestrator.agent.md)
when a request calls for coordinated specialist work. It may implement directly
or delegate, but must obtain independent review of its own work. Delegation
does not waive the independent architecture review gate.

For coordinated deliveries, obtain independent integrated verification from
[starlights-reviewer](../../.github/agents/starlights-reviewer.agent.md).
Implementation specialists run focused checks; QA runs the final full build
and suite and checks the original acceptance criteria without implementing repairs.
The orchestrator or assigned implementer uses
[starlights-git-ops](../../.agents/skills/starlights-git-ops/SKILL.md) for
local Git and authorized issues, pull requests and CI/CD operations.
Coordinate checkout changes before workers start and tie delivery decisions to
the verified change snapshot. Using the skill does not authorize
publication, remote merging or deployment.

The orchestrator or assigned implementer assembles authorized worker branches
in dependency order before QA. Application conflict resolution belongs to the
implementation specialists; the operation owner completes integration after
their repairs. For shared-checkout work, identify the combined snapshot without
requiring a branch merge.
Record the integration commit and any included uncommitted changes. Hold the
snapshot stable during QA; subsequent changes require renewed verification.

The coordinator assigns and each specialist confirms
[verification resources](../agentic-workflow/LOCAL-WORKFLOW.md#verification-resources) before
execution, including direct invocation. Apply that policy's serialization,
cleanup and restricted-network preflight requirements.

Check actual runtime capabilities before relying on an agent. The reviewer
needs read/search, execution and browser verification for QA; the architect
needs proposal hashing and its assigned review records. Ruleset extraction
requires an execution-capable agent using the
[Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md) and pdf skill.
Reviewers edit only their assigned reports, not reviewed files. Report missing
capabilities or use an allowed alternative. Tool lists and role boundaries are
instructions, not filesystem security guarantees.
