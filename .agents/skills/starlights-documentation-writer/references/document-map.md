# Documentation ownership and migration map

## Contents

- [Engineering standards](#engineering-standards)
- [Workflow and temporary development policy](#workflow-and-temporary-development-policy)
- [Navigation and vocabulary](#navigation-and-vocabulary)
- [Requirements and evidence](#requirements-and-evidence)

Use this map when choosing a document's owner or preparing an authorized
migration. Engineering standards and workflow list current owners; the remaining
source-to-target mappings are not instructions to move files during every
writing task. Check which paths exist before linking.

## Engineering standards

| Owns | Current document |
| --- | --- |
| Architecture and event contracts | [Architecture](../../../../docs/standards/ARCHITECTURE.md) |
| C# engineering requirements | [C#](../../../../docs/standards/CSHARP.md) |
| Harness reuse and integration verification | [Integration testing](../../../../docs/standards/INTEGRATION-TESTING.md) |
| Shared visual direction | [UI design](../../../../docs/standards/UI-DESIGN.md) |
| Landing-page design | [Landing page](../../../../docs/standards/UI-DESIGN-LANDING.md) |
| Character builder design | [Character builder](../../../../docs/standards/UI-DESIGN-BUILDER.md) |

`docs/standards/TESTING.md` is the target owner for general testing requirements:
test levels, meaningful assertions, fixtures and coverage selection. Create it
when authorized consolidation has actual content to own, not as an empty page.
Keep harness, driver, isolation and event/state verification details in the
integration-testing standard. Execution schedules and acceptance gates remain
workflow policy.

Architecture owns event meaning, publication and delivery guarantees, and
module boundaries. Testing references these contracts; it does not invent
production events solely to coordinate tests.

## Workflow and temporary development policy

| Owns | Current document |
| --- | --- |
| Permissions, records, coordination and delivery gates | [Local workflow](../../../../docs/agentic-workflow/LOCAL-WORKFLOW.md) |
| Requirements authoring, decision triage and review | [Specification authoring process](../../../../docs/agentic-workflow/SPECIFICATION-PROCESS.md) |

| Existing source | Target |
| --- | --- |
| `docs/guidance/PROTOTYPING.md` | `docs/development/PROTOTYPING.md` |
| `docs/guidance/RULESET-CONTENT-LOADING.md` | `docs/reference/RULESET-CONTENT-LOADING.md` |

Specification authoring is a workflow, distinct from product specifications.
The Ruleset content-loading page describes the implemented pipeline; stable
format requirements remain owned by content specifications.

Prototype-phase policy owns temporary scope/verification rules and the
exception for compatibility with older pre-release application saves. Preserve
current-increment acceptance, ownership, failure visibility and explicit
content-pin migration requirements. Record expiry or replacement conditions;
permanent standards link to this exception rather than repeat it.

## Navigation and vocabulary

- `README.md`: product introduction and contributor setup/navigation.
- `docs/README.md`: index of specifications, standards, workflow, development
  policy, references and evidence locations that actually exist.
- `docs/agentic-workflow/README.md`: agent entry points, lifecycle and roles.
- `docs/AGENTIC_ROADMAP.md`: existing navigation pointer, not a second workflow
  policy or a progress ledger. Consolidating/removing it needs explicit scope
  and a check of its inbound links.
- `GLOSSARY.md`: shared domain meanings and avoided synonyms. Update it for a
  genuinely new or changed domain concept, not every technical implementation
  term. Reuse an existing term where its meaning matches.
- Root and nested `AGENTS.md`: scoped routing and essential constraints.
- `.github/agents/`: repository agent identities, roles and boundaries.
- `.agents/skills/`: reusable agent procedures and their necessary resources.

## Requirements and evidence

Keep stable product behavior in `docs/specifications/`. A README summarizes
and links it without creating competing requirements. Preserve independent
requirements and architecture approval when the underlying change triggers
those gates; moving unchanged prose is not itself a product redesign.

Keep concise current delivery status in `docs/ROADMAP.md`, snapshot evidence in
`progress/`, and historical improvement proposals in `assets/retrospectives/`.
Git-ignored request records remain local workflow records, not durable public
documentation or a replacement for stable specifications.
