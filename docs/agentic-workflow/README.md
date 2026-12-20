# Starlights Agentic Workflow

## Contents

- [Start or resume work](#start-or-resume-work)
- [Lifecycle](#lifecycle)
- [Roles](#roles)
- [Records and permissions](#records-and-permissions)
- [Policies and procedures](#policies-and-procedures)
- [Learning records](#learning-records)

Starlights uses a local workflow with two agent roles: an implementer that owns a
slice from scope to delivery, and a fresh, independent verifier. Handoffs
happen only between them, through [packets](HANDOFF.md). These instructions
are not a deployed service.

## Start or resume work

Handle small, clearly scoped fixes, removals, test cleanups and documentation
edits directly, with applicable checks and verification gates. Use
[starlights-maintenance](../../.agents/skills/starlights-maintenance/SKILL.md)
for one autonomous test-cleanup cycle. Use
[starlights-scout](../../.agents/skills/starlights-scout/SKILL.md) to rank
evidence-backed improvement candidates or to implement one in a worktree.

1. Provide a request or a local ticket. To prepare a ticket first, use
   [starlights-write-ticket](../../.agents/skills/starlights-write-ticket/SKILL.md).
   Saving a ticket does not start implementation.
2. Select the [starlights-implementer](../../.github/agents/starlights-implementer.agent.md)
   agent, or ask the current agent to use it, with the ticket text or path. A
   resumed implementer continues from `request.md`, Git history and the
   latest packet.
3. The implementer reports progress, verdicts and blockers in the conversation.
   It asks only for decisions or permissions it cannot safely resolve.

## Lifecycle

This diagram summarizes the workflow; the linked policies own the details and
exceptions.

```mermaid
flowchart TD
    A[Request or ticket] --> B[Implementer: scope, acceptance checklist, tier]
    B --> C{Specification or design gate?}
    C -->|Yes| D[Verifier: specification review or design check]
    D -->|Rejected| B
    D -->|Approved| E
    C -->|No| E[Implementer: test-first implementation and focused checks]
    E --> F[Implementer: commit and handoff packet]
    F --> G[Verifier: diff, test quality, red check, tier checks]
    G -->|Failed, up to two rounds| H[Implementer: repair all findings]
    H --> F
    G -->|Failed twice| I[Escalate to requester]
    G -->|Passed| J[Report local delivery]
```

The implementer does sequential work in one context. Parallel lanes are used only
when the requester asks for them; a lead implementer then dispatches one implementer
per journey and verifies the combined result once. Layer lanes, such as
frontend and backend, start only after their shared contract is frozen and
design-checked. See [lead mode](../../.github/agents/starlights-implementer.agent.md#lead-mode).

Requirements and design gates are separate and selective; existing approved
requirements and designs can be reused. Unavailable permissions, evidence or
required checks block the affected work rather than passing it. Final
verification uses the applicable
[verification tier](LOCAL-WORKFLOW.md#verification-tiers); the
[small-change exception](LOCAL-WORKFLOW.md#gates-and-local-delivery) limits
checks for qualifying work. Where authorized, commit frequent, cohesive,
working increments. For frontend work, the implementer runs focused browser
checks and the verifier exercises the affected journeys.

## Roles

| Agent | Responsibility |
| --- | --- |
| [Implementer](../../.github/agents/starlights-implementer.agent.md) | Scopes, designs, implements test-first and checks a slice across backend and frontend; writes packets, repairs findings and leads lanes when requested. Never approves its own work. |
| [Verifier](../../.github/agents/starlights-verifier.agent.md) | Fresh and independent, ideally on another vendor's model. Checks designs and specifications, and verifies deliveries, including test quality, without editing source. |

## Records and permissions

The default is **local-only** work. Durable state is Git history plus the
minimal files in `.agent-work/<request-id>/`: `request.md`, an optional
`plan.md`, design proposals and handoff packets. There are no status files or
progress logs. See [records and recovery](LOCAL-WORKFLOW.md#records-and-recovery).

Permissions for dependency access, local Git and remote operations follow
[local workflow](LOCAL-WORKFLOW.md#permissions) and requester restrictions.
Assignment to an agent does not expand them. Checks use assigned or isolated
resources; restricted-network work requires the applicable
[offline preflight](PROCEDURES.md#offline-verification-preflight).
If tools, evidence or a required verification are unavailable, the work is
reported as blocked rather than complete.

When resuming requests started under the former orchestrator, reviewer and
architect roles, give remaining work to the implementer and reviews to the
verifier. Retain historical records and approvals.

For Ruleset semantics and mechanics evidence, agents use the
[Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md). The implementer
uses [starlights-git-ops](../../.agents/skills/starlights-git-ops/SKILL.md),
[starlights-planning](../../.agents/skills/starlights-planning/SKILL.md) and
[starlights-specification](../../.agents/skills/starlights-specification/SKILL.md)
as needed.

## Policies and procedures

The documents below own policy; agent definitions assign role
responsibilities, skills describe procedures, and prompts are task entry
points. Link to the owning policy rather than copying its full rules and
exceptions into each entry point.

- [Local workflow](LOCAL-WORKFLOW.md): permissions, records,
  escalation and verification gates.
- [Situational procedures](PROCEDURES.md): branch cleanup, uncommitted
  snapshots, offline preflight and instrumentation requests.
- [Handoff packets](HANDOFF.md): the handoff, verdict and stop templates.
- [Specification authoring process](SPECIFICATION-PROCESS.md): requirements,
  evidence, decision triage and approval.
- [Architecture standard](../standards/ARCHITECTURE.md): design boundaries,
  independent design checks and diff comparison.
- [Testing standard](../standards/TESTING.md): test-first work and meaningful tests.
- [Repository instructions](../../AGENTS.md): product, implementation and
  verification conventions.

## Retrospectives

- [Retrospectives](../../assets/retrospectives/) preserve historical lessons and
  improvement proposals, not additional workflow instructions.

Follow the [repository retrospective policy](../../AGENTS.md#agent-retrospectives)
for storage and evidence portability.
