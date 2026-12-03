# Repository instructions

## Context

- **Documentation:** Use [starlights-documentation-writer](.agents/skills/starlights-documentation-writer/SKILL.md) when authoring, reviewing or restructuring documentation, including READMEs, glossary and agent-facing files. It defines the target layout and safe migration procedure.
- **Product and architecture:** For feature work, read [the specification](docs/specifications/SPECIFICATION.md); use [the roadmap](docs/ROADMAP.md) for delivery scope and distinguish the planned target from the current implementation.
- **Specification authoring:** When refining requests or changing agreed behavior, use [starlights-specification](.agents/skills/starlights-specification/SKILL.md) and follow [specification authoring process](docs/agentic-workflow/SPECIFICATION-PROCESS.md), including selective upfront review and blocker escalation.
- **Planning:** For broad feature decomposition or implementation plans, use [starlights-planning](.agents/skills/starlights-planning/SKILL.md).
- **Architecture and agent workflow:** For changes introducing or modifying shared contracts, module dependencies or Ruleset extension points, follow [the architecture standard](docs/standards/ARCHITECTURE.md), including its independent review gate before implementation.
- **Domain language and rules:** For Character or content work, read [the glossary](GLOSSARY.md), [content contracts](docs/specifications/CONTENT-AND-COMPUTATION.md), and the relevant [character rules](docs/specifications/CHARACTER-RULES.md) and [behavior examples](docs/specifications/BEHAVIOR.md). Consult [the content example](docs/specifications/CONTENT-EXAMPLE.md) when working on the content format.
- **Ruleset semantics:** Use [starlights-ruleset](.agents/skills/starlights-ruleset/SKILL.md) for Character mechanics, Ruleset content, semantic design, or review of their requirements and implementation.
- **Ruleset source PDFs:** When Character mechanics or Ruleset content require rules evidence, use the [pdf skill](.agents/skills/pdf/SKILL.md) to inspect local PDF assets under `assets/rulesets/<Ruleset>/`; follow [specification authoring process](docs/agentic-workflow/SPECIFICATION-PROCESS.md) for evidence and permissions. Do not treat implementation output or JSON as the rules oracle.
- **C# work:** Read [the C# standard](docs/standards/CSHARP.md) when creating, changing, reviewing or refactoring C# code.
- Check `global.json`, project files and `src/frontend/package.json` for the current SDK, dependencies and scripts; do not assume the target stack is already implemented.
- **UI and visual design:** For any work on the landing page, website look and feel, or new frontend pages, read [the UI design standard](docs/standards/UI-DESIGN.md) first (palette, typography, layout, the star-map roadmap, motion, imagery, light theme) and follow it. Update that document in the same change when the design changes.

## Local workflow

- **Local workflow and permissions:** Start with the [workflow overview](docs/agentic-workflow/README.md) for entry points and roles. Follow [local workflow](docs/agentic-workflow/LOCAL-WORKFLOW.md) for dependency access, local Git coordination, explicit restrictions and remote operations. Use `.agent-work/` for temporary tickets and reports.
- **Prototyping phase:** Before the first release, follow [prototyping policy](docs/development/PROTOTYPING.md) for increment scope, saved-Character compatibility, content verification and proportionate checks.
- **Git and delivery:** Use [starlights-git-ops](.agents/skills/starlights-git-ops/SKILL.md) for Git, integration, GitHub or CI/CD operations, within the applicable permissions and role boundaries.
- **Ticket preparation:** When asked to draft, refine or save a local ticket for the orchestrator, use [starlights-write-ticket](.agents/skills/starlights-write-ticket/SKILL.md).

## Architecture and implementation

- Preserve modular boundaries: modules own their data, communicate through explicit contracts or domain events, and do not modify each other's tables. Keep identity entities inside the identity module; other modules reference an owner by identifier.
- Follow the specification's domain-first composition and vertical slices. Aggregate roots control mutations and invariants; Ruleset-specific behavior stays in its module. Persistence adapts to the domain rather than requiring ORM-driven domain inheritance.
- Prefer immutable values, explicit access modifiers, nullable reference types, async I/O and constructor injection. Trust non-nullable DI parameters; add null checks only where runtime input requires them.
- Use explicit EF Core configurations for mapped entities and migrations for schema changes. Follow the relevant module's existing mapping and migration layout.
- Use ASP.NET Core Minimal APIs with request validation, authentication, ownership and authorization at the appropriate boundary. Allow anonymous access only when specifically required. Migrate existing FastEndpoints endpoints according to the roadmap.
- For frontend work, use the existing npm workspaces, feature folders, TanStack Query and shared UI packages. Follow the specification's same-origin `/api` direction and regenerate affected API contracts through the [documented OpenAPI workflow](README.md#frontend-dependencies). For UI reuse and app-versus-package placement, follow [frontend guidance](src/frontend/AGENTS.md); for how it should look, follow [the UI design standard](docs/standards/UI-DESIGN.md).
- Instrument endpoint actions, domain operations and persistence with structured Serilog logs and correlated OpenTelemetry traces, including relevant outcomes and failures. Instrument domain operations at an appropriate boundary without coupling the domain model to telemetry infrastructure. Exclude credentials, private character content and other sensitive data from logs and traces.
- When changing source generators, retain analyzer references in generator tests.

## Verification

- **Integration tests and reuse:** Before designing, adding, changing or reviewing
  integration tests, read [integration testing standard](docs/standards/INTEGRATION-TESTING.md).
  It defines mandatory harness reuse, prerequisite improvements, reusable user
  journeys and event-based verification.
- Add focused tests for changed behavior and its important error and edge cases. Use MSTest, AwesomeAssertions and Moq for .NET tests; use endpoint integration tests rather than endpoint unit tests. Use Reqnroll and C# Playwright for selected end-to-end journeys.
- For code changes, follow [verification gates](docs/agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery): focused checks at green-base, implementation and handoff; the full .NET suite only at independent final acceptance. Use `--project` when selecting a project with `dotnet test`. Run applicable frontend build and lint scripts for frontend changes; report any validation that cannot be run.
- **Browser verification:** Prefer VS Code's integrated browser for running, exploring, debugging, and verifying the application. Exercise affected user journeys and inspect relevant console/network failures rather than relying solely on builds or API calls. Use another browser or headless tooling when necessary, and explain any limitation. Browser checks complement automated tests.
- Follow existing test and project patterns, preserve unrelated changes, and update directly affected documentation.

## Agent retrospectives

- For meaningful agent-process lessons, requested retrospectives, or requested workflow improvements, use [starlights-workflow-improvement](.agents/skills/starlights-workflow-improvement/SKILL.md).
- Store repository retrospectives in [assets/retrospectives/](assets/retrospectives/), separate from [assets/learnings/](assets/learnings/). Keep each lesson understandable without private or temporary evidence; label Git-ignored request-record links as local, nonportable references.

## Agent and skill naming

- Prefix repository-authored agent and skill names with `starlights-`. Keep imported third-party skills under their upstream names.

## Commits

- Use a single-line Conventional Commit subject with one of: `feat`, `fix`, `refactor`, `perf`, `style`, `test`, `docs`, `build`, `ops`, `chore`, and include any system-required trailer.
