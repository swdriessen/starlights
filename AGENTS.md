# Repository instructions

## Context

Agents must read and follow the applicable documents before making changes:

- **Documentation:** Use [starlights-documentation-writer](.agents/skills/starlights-documentation-writer/SKILL.md), including for READMEs, glossary and agent-facing files.
- **Feature work:** Read [the specification](docs/specifications/SPECIFICATION.md) and [roadmap](docs/ROADMAP.md); distinguish the target from current implementation.
- **Requirements:** Use [starlights-specification](.agents/skills/starlights-specification/SKILL.md) and the [specification process](docs/agentic-workflow/SPECIFICATION-PROCESS.md) when refining requests or changing agreed behavior.
- **Code and architecture:** Read the [architecture standard](docs/standards/ARCHITECTURE.md) for the stack, module boundaries, persistence, APIs and observability. Shared-contract, module-dependency and Ruleset-extension changes require its independent review before implementation.
- **C#:** Read the [C# standard](docs/standards/CSHARP.md) for creation, changes, review and refactoring.
- **Frontend:** Read the [frontend standard](docs/standards/FRONTEND.md). For landing-page, visual-design or new-page work, also follow the [UI design standard](docs/standards/UI-DESIGN.md).
- **Character and content:** Read the [glossary](GLOSSARY.md), [content contracts](docs/specifications/CONTENT-AND-COMPUTATION.md), relevant [Character rules](docs/specifications/CHARACTER-RULES.md) and [behavior examples](docs/specifications/BEHAVIOR.md); consult the [content example](docs/specifications/CONTENT-EXAMPLE.md) for format work.
- **Ruleset semantics and evidence:** Use [starlights-ruleset](.agents/skills/starlights-ruleset/SKILL.md); use the [pdf skill](.agents/skills/pdf/SKILL.md) for local source PDFs. Follow the specification process for evidence and permissions, not implementation-derived rules assumptions.

## Local workflow

- All work must follow [local workflow](docs/agentic-workflow/LOCAL-WORKFLOW.md) for permissions, dependency access, records, resource ownership and verification gates. See the [workflow overview](docs/agentic-workflow/README.md) for the implementer and verifier roles and entry points; keep `.agent-work/` to the minimal records local workflow requires.
- Before the first release, follow [prototyping policy](docs/development/PROTOTYPING.md).
- For broad planning, use [starlights-planning](.agents/skills/starlights-planning/SKILL.md); for local ticket preparation, use [starlights-write-ticket](.agents/skills/starlights-write-ticket/SKILL.md).
- For Git, integration, GitHub or CI/CD operations, use [starlights-git-ops](.agents/skills/starlights-git-ops/SKILL.md) within the applicable permissions.

## Verification

- For code or test changes, follow the [testing standard](docs/standards/TESTING.md). Before designing, adding, changing or reviewing integration tests, also read the [integration-testing standard](docs/standards/INTEGRATION-TESTING.md).
- Preserve unrelated changes and update directly affected documentation.

## Agent retrospectives

- Agents must watch for reusable workflow friction throughout each task and reassess at meaningful checkpoints and before handoff.
- For meaningful, supported lessons or requested retrospectives/improvements, agents must use [starlights-workflow-improvement](.agents/skills/starlights-workflow-improvement/SKILL.md). Routine progress alone does not require a retrospective; applying proposed improvements requires authorization.
- Store retrospectives in [assets/retrospectives/](assets/retrospectives/), separate from [assets/learnings/](assets/learnings/). Keep lessons understandable without private evidence; label Git-ignored record links as local and nonportable.

## Agent and skill naming

- Prefix repository-authored agent and skill names with `starlights-`. Keep imported third-party skills under their upstream names.

## Commits

- Every commit must use a single-line Conventional Commit subject with one of: `feat`, `fix`, `refactor`, `perf`, `style`, `test`, `docs`, `build`, `ops`, `chore`, and include any system-required trailer.
