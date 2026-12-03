# Starlights Agentic Workflow

## Contents

- [Start or resume work](#start-or-resume-work)
- [Lifecycle](#lifecycle)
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

```mermaid
flowchart TD
    A[Request or ticket] --> B[Short acceptance checklist]
    B --> C{Upfront review needed?}
    C -->|Requirements or architecture gate| D[Independent review]
    C -->|No| E[Implement and run focused checks]
    D -->|Approved| E
    D -->|Rejected| I[Revise requirements or design]
    I --> D
    E --> F[Integrate stable snapshot]
    F --> G[Independent QA and final checks]
    G -->|Repair needed| E
    G -->|Full feature verified| H[Report local delivery]
```

An ordinary ticket is enough; detailed planning and upfront specification
review are selective. Existing approved requirements and designs can be reused.
Independent stories can run in parallel in isolated worktrees when authorized
under the [checkout rules](LOCAL-WORKFLOW.md#green-base-and-checkout-ownership),
then integrate in dependency order. A story pass does not complete the feature: final QA
checks the full requested scope. Where authorized, make frequent cohesive,
working commits after focused checks to support recovery and human review.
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
