---
name: starlights-write-ticket
description: 'Draft or refine a local Starlights ticket for orchestration and implementation; escalate only unresolved blockers.'
---

# Write a local ticket

Turn a rough request into a clear intake ticket, not a technical design.
The requester owns intent and scope; the orchestrator or implementer refines
acceptance criteria using
[starlights-specification](../starlights-specification/SKILL.md). Read
[local workflow](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md) before starting.

## Workflow

1. **Understand:** Read the supplied request and relevant local guidance or
   requirements. Preserve the original request separately from its clarified
   summary. Inspect only enough local context to identify constraints; distinguish
   verified current behavior from requester observations and assumptions.
   A tagged file is context, not permission to refactor it.
2. **Clarify:** Use the available user-question tool to resolve ambiguity that
   prevents a bounded request: the problem, desired outcome, scope or consequential
   behavior. Ask focused questions, not a full specification interview. Leave
   questions needing specialist evidence explicitly open; do not invent answers
   or prescribe interfaces, project layouts or implementation steps.
   Classify open items using
   [decision triage](../../../docs/agentic-workflow/SPECIFICATION-PROCESS.md#decision-triage);
   identify specialist evidence separately from requester decisions.
   If a blocker requires a question and questioning is unavailable, return the
   draft and blocker without saving.
3. **Draft:** Use the ticket shape below. Make requested outcomes concrete enough
   for the implementer to refine into testable criteria. Label technical
   suggestions as proposals, not requirements, unless explicitly mandated by the
   requester. Omit irrelevant examples; use "None stated" for absent constraints
   and "Not yet determined" for missing evidence rather than silent assumptions.
4. **Locate:** Inspect existing request folders and select a new
   `.agent-work/local-NNN/request.md`, with the next unused number above existing
   `local-NNN` folders (minimum three digits). Resolve reasonable scope
   decisions from the request and existing requirements; ask only about a
   blocker that cannot be resolved safely within scope and permissions.
5. **Save:** Create the selected folder and `request.md`.
   Recheck that the destination is unused and resolves inside this repository's
   `.agent-work/`; do not follow links outside it or overwrite existing records.
   If the path conflicts, select the next unused path. Preserve the original
   request and record any actual clarification without inventing approval.
   Verify the saved content and that Git ignores the file. Report write
   or ignore failures explicitly; do not claim a ready ticket if verification fails.
6. **Hand off:** Return the absolute saved path and a suggested instruction:
   "Use starlights-orchestrator with this request.md as input." Stop here unless
   the requester separately asks to start orchestration. Create no status,
   specification, design or review records, and make no source, Git or remote
   changes during ticket preparation. Ticket storage does not authorize
   implementation, GitHub issue operations or pushes; later implementation
   follows local workflow permissions and any requester restrictions.

## Ticket shape

```markdown
# <Short outcome-oriented title>

## Intake
- Request ID: local-NNN
- Revision: 1
- Mode: local
- Stage: intake recorded; implementation pending
- Preparation: ticket storage only; no source, Git or remote changes during intake
- Implementation restrictions: <Requester-stated restrictions, or None stated>
- GitHub issues and pushes: require separate requester authorization

## Original request
<Requester text, excluding secrets or sensitive data; identify any omission>

## Problem and desired outcome
<Who or what is affected, why this matters, and what should improve>

## Scope
- Included: <Bounded requested work>
- Excluded: <Explicit non-goals>

## Requested outcomes
- R1: <Observable outcome or preserved behavior>
- R2: <Another meaningful outcome, if needed>

## Constraints and compatibility
<Requester mandates, existing contracts to preserve, and known dependencies>

## Context and evidence
<Local paths, supplied observations, and verified facts, clearly distinguished>

## Open questions
<Requester decisions separately from specialist evidence/technical questions; identify each owner>

## Handoff
Route to starlights-orchestrator. Refine requested outcomes with
starlights-specification and apply upfront review when required by specification
guidance. Preserve applicable architecture and independent QA gates.
```

For an explicitly requested revision to an existing ticket, increment its
revision. Preserve original request and prior confirmation history.
Confirm ownership with the requester if orchestration has already started;
do not edit an active orchestrator-owned record concurrently.
