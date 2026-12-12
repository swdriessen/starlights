# Starlights Agentic Workflow

## Contents

- [Start or resume work](#start-or-resume-work)
- [Lifecycle](#lifecycle)
  - [Planning](#planning)
  - [Implementation and delivery](#implementation-and-delivery)
- [Roles](#roles)
- [Records and permissions](#records-and-permissions)
- [Policies and procedures](#policies-and-procedures)
- [Learning records](#learning-records)

Starlights uses a local workflow: an orchestrator can implement directly or
coordinate specialists, with independent review of delivery and selected
requirements and designs. These instructions are not a deployed service.

## Start or resume work

Handle small, clearly scoped fixes, removals, test cleanups and documentation
edits directly, with applicable checks and review gates. Use
[starlights-maintenance](../../.agents/skills/starlights-maintenance/SKILL.md)
for one autonomous test-cleanup cycle. The orchestration entry point below is
for explicitly requested orchestration, resuming coordinated delivery or work
needing coordinated assignments; a local request alone does not require it.

1. Provide a request or a local ticket. To prepare a ticket first, use
   [starlights-write-ticket](../../.agents/skills/starlights-write-ticket/SKILL.md).
   Saving a ticket does not start implementation.
2. Use [starlights-implement](../../.agents/skills/starlights-implement/SKILL.md)
   with the ticket text or path to start or resume orchestration. Existing
   records and unchanged approvals are reused.
3. The orchestrator reports progress, findings and blockers. It asks for
   decisions or permissions when specialists cannot safely resolve them.

## Lifecycle

These diagrams summarize the workflow; the linked policies own the details and
exceptions.

### Planning

```mermaid
flowchart TD
    A[Request or ticket] --> B[Acceptance checklist and scope]
    B --> C{Broad or coordinated work?}
    C -->|Yes| D[Plan stories, dependencies and ownership]
    C -->|No| E[Handle directly]
    D --> F{Upfront requirements review required?}
    E --> F
    F -->|Yes| G[Independent requirements review]
    G -->|Rejected| H[Revise requirements]
    H --> G
    G -->|Approved| I{Architecture review required?}
    F -->|No| I
    I -->|Yes| J[Proposal and independent architecture review]
    J -->|Rejected| K[Revise design]
    K --> J
    J -->|Approved| X[Select verification tier and required gates]
    I -->|No| X
    X --> L[Handoff: scope, criteria, tier and approvals]
```

### Implementation and delivery

```mermaid
flowchart TD
    L[Handoff: scope, criteria, tier and approvals] --> W[Prepare checkout, resources and applicable baseline checks]
    W --> B{Applicable baseline checks satisfied?}
    B -->|Yes| M[Implement and run focused checks]
    B -->|No| Z[Resolve blocker or report unverified]
    M --> N{Prerequisite gate required?}
    N -->|Yes| O[Complete prerequisite integration and required gate]
    O -->|Passed| P[Continue dependent work]
    P --> M
    O -->|Repair needed| M
    N -->|No| Q[Prepare stable combined snapshot and handoff]
    Q --> R{Code work?}
    R -->|Yes| S[Independent QA: focused or full tier]
    R -->|No| T[Applicable documentation checks and review gates]
    S -->|Repair needed| U[Repair and rerun affected checks]
    T -->|Repair needed| U
    U --> Q
    S -->|Full requested scope verified| V[Report local delivery]
    T -->|Required checks passed| V
```

An ordinary ticket is enough; detailed planning and upfront specification
review are selective. Existing approved requirements and designs can be reused.
Requirements and architecture reviews are separate gates; a material change
may require returning to the appropriate gate. Unavailable permissions,
evidence or required checks block the affected work rather than passing it.
An evidenced unrelated baseline failure can be separated from passing affected
checks under the [checkout rules](LOCAL-WORKFLOW.md#green-base-and-checkout-ownership).
Stories share the feature worktree and branch. Additional worktrees for
parallel stories require explicit requester approval under the checkout rules.
An explicit prerequisite gate may require
acceptance before integration. A story pass does not complete the feature:
final QA checks the full requested scope using the applicable
[verification tier](LOCAL-WORKFLOW.md#verification-tiers). The
[small-change exception](LOCAL-WORKFLOW.md#gates-and-local-delivery) limits
baseline and local final checks for qualifying work. Where
authorized, make frequent cohesive, working commits after focused checks to
support recovery and human review.
For frontend work, implementation includes focused browser checks; independent
QA exercises the affected acceptance journeys on the integrated snapshot. See
[work hierarchy and planning](LOCAL-WORKFLOW.md#work-hierarchy-and-plans)
and the [roadmap](../ROADMAP.md).

## Roles

| Agent | Responsibility |
| --- | --- |
| [Orchestrator](../../.github/agents/starlights-orchestrator.agent.md) | Implements directly or coordinates assignments, gates and delivery; does not review its own work. |
| [Independent reviewer](../../.github/agents/starlights-reviewer.agent.md) | Reviews requirements when needed and executes integrated QA independently. |
| [Implementer](../../.github/agents/starlights-implementer.agent.md) | Proposes, implements and verifies assigned backend and frontend changes, including complete user journeys. |
| [Architect](../../.github/agents/starlights-architect.agent.md) | Independently reviews applicable shared-contract, module dependency and Ruleset extension designs. |

## Records and permissions

The default is **local-only** work. The orchestrator maintains
`.agent-work/local-NNN/status.md` and the records needed for the request.
Records identify ownership, applicable approvals,
snapshots, checks and blockers; preserved historical verdicts do not imply
current approval. Keep the status tables current without a running action log;
add a short timeline TL;DR when the feature is finished. These files are
Git-ignored working records, not backups.
See [records and recovery](LOCAL-WORKFLOW.md#records-and-ownership).

Permissions for dependency access, local Git and remote operations follow
[local workflow](LOCAL-WORKFLOW.md#permissions) and
requester restrictions. Assignment to an agent does not expand them. Checks use assigned or isolated resources; restricted-network work
requires the applicable
[offline preflight](LOCAL-WORKFLOW.md#offline-verification-preflight).
If tools, evidence or a required review are unavailable, the work is reported
as blocked rather than complete.

When resuming older requests, assign remaining backend or frontend work to the
implementer and specification or QA reviews to the independent reviewer.
For Ruleset semantics and mechanics evidence, agents use the
[Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md); an assigned
execution-capable agent records source evidence. Retain historical role names,
reports and approvals.

For authorized Git and delivery operations, the orchestrator or assigned
implementer uses [starlights-git-ops](../../.agents/skills/starlights-git-ops/SKILL.md).
The orchestrator or implementer uses [starlights-planning](../../.agents/skills/starlights-planning/SKILL.md)
and [starlights-specification](../../.agents/skills/starlights-specification/SKILL.md)
for assigned planning and requirements.

## Policies and procedures

The documents below own policy; agent definitions assign role
responsibilities, skills describe procedures, and prompts are task entry
points. Link to the owning policy rather than copying its full rules and
exceptions into each entry point.

- [Local workflow](LOCAL-WORKFLOW.md): permissions, records,
  escalation and verification preflight.
- [Specification authoring process](SPECIFICATION-PROCESS.md): requirements,
  evidence, decision triage and approval.
- [Architecture standard](../standards/ARCHITECTURE.md): design boundaries,
  independent review and integrated comparison.
- [Repository instructions](../../AGENTS.md): product, implementation and
  verification conventions.

## Learning records

- [Retrospectives](../../assets/retrospectives/) preserve historical lessons and
  improvement proposals, not additional workflow instructions.
- [Learnings](../../assets/learnings/) include dated review inventories; assess
  their current applicability before requesting changes.

Follow the [repository retrospective policy](../../AGENTS.md#agent-retrospectives)
for storage and evidence portability.
