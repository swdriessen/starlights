# Starlights Agentic Workflow

Starlights uses a local software factory: an orchestrator coordinates
specialist agents, while independent reviewers check requirements, design and
delivery. The agents and guidance in this repository define the workflow;
they are not a separate deployed service.

## Start or resume work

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
    A[Request or local ticket] --> B[Orchestrator: scope and route]
    B --> C[Planner: preliminary stories for broad work]
    C --> D[Specification author: requirements and self-check]
    D --> E[Independent specification review]
    E -->|Rejected| D
    E -->|Approved| F[Specialists: bounded design]
    F --> G{Architecture review required?}
    G -->|Yes| H[Independent architecture review]
    H -->|Rejected| F
    H -->|Approved or waived| I[Plan tasks and prepare verification]
    G -->|No| I
    I --> J[Implement and verify tasks]
    J --> K[Integrate stable snapshot]
    K --> L[Architecture diff review when applicable]
    L --> M[Independent QA]
    M -->|Repair needed| J
    M -->|Story verified| N[Continue remaining stories]
    N --> D
    M -->|Full feature verified| O[Report local delivery]
```

For small, self-contained changes, the planner handoff can be skipped. Existing
approved requirements and designs can be reused where applicable. A story may
be verified independently, but the feature remains open until its full scope
passes integrated verification. Review findings return to the owning
specialist; approval and QA are not self-certification.

The planner structures work as **epic → feature → user story → task**. Plans
show the hierarchy, dependencies and pending work; tasks can include technical
prerequisites and checks. See
[work hierarchy and planning](../guidance/LOCAL-WORKFLOW.md#work-hierarchy-and-plans)
and the [roadmap](../ROADMAP.md).

## Roles

| Agent | Responsibility |
| --- | --- |
| [Orchestrator](../../.github/agents/starlights-orchestrator.agent.md) | Coordinates assignments, status, gates and delivery; does not implement or approve its own work. |
| [Planner](../../.github/agents/starlights-planner.agent.md) | Proposes user stories before specification and dependency-aware tasks after applicable approvals. |
| [Specification author](../../.github/agents/starlights-specification-author.agent.md) | Refines the request into testable requirements and checks the draft before review. |
| [Specification reviewer](../../.github/agents/starlights-specification-reviewer.agent.md) | Independently approves or rejects the exact specification snapshot. |
| [Ruleset expert](../../.github/agents/starlights-ruleset-expert.agent.md) | Evaluates rules and content semantics and records source evidence. |
| [Backend](../../.github/agents/starlights-backend.agent.md) and [frontend](../../.github/agents/starlights-frontend.agent.md) | Propose, implement and verify their assigned changes. |
| [Architect](../../.github/agents/starlights-architect.agent.md) | Independently reviews applicable shared-contract, module dependency and Ruleset extension designs. |
| [QA reviewer](../../.github/agents/starlights-qa-reviewer.agent.md) | Independently checks the integrated snapshot and executes required verification. |
| [Git Ops](../../.github/agents/starlights-git-ops.agent.md) | Handles authorized Git, integration and delivery operations. |

## Records and permissions

The default is **local-only** work. The orchestrator maintains
`.agent-work/local-NNN/status.md` and assigned records for the request, plan,
specification, proposals and reviews. Records identify ownership, approvals,
snapshots, checks and blockers; preserved historical verdicts do not imply
current approval. These files are Git-ignored working records, not backups.
See [records and recovery](../guidance/LOCAL-WORKFLOW.md#records-and-ownership).

Remote access, downloads and local Git mutations require explicit requester
authorization. Assignment to an agent or confirmation of a ticket does not
grant it. Checks use assigned or isolated resources; restricted-network work
requires the applicable
[offline preflight](../guidance/LOCAL-WORKFLOW.md#offline-verification-preflight).
If tools, evidence or a required review are unavailable, the work is reported
as blocked rather than complete.

## Further guidance

- [Local workflow](../guidance/LOCAL-WORKFLOW.md): permissions, records,
  escalation and verification preflight.
- [Specification guidance](../guidance/SPECIFICATION-GUIDANCE.md): requirements,
  evidence, decision triage and approval.
- [Architecture guidance](../guidance/ARCHITECTURE-GUIDANCE.md): design boundaries,
  independent review and integrated comparison.
- [Repository instructions](../../AGENTS.md): product, implementation and
  verification conventions.
