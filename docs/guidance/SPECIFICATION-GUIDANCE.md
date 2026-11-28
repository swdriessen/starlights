# Specification guidance

Use this guidance when turning an issue or user request into requirements,
refining a roadmap slice or changing an agreed specification. Specification
writing defines the intended outcome; implementation proposals describe how
to achieve it. Neither substitutes for the other.

## Ownership and document placement

- [starlights-specification-author](../../.github/agents/starlights-specification-author.agent.md)
  owns request refinement and approved product requirements. The requester
  decides scope and consequential behavior; the author does not self-approve.
- Read [the specification](../specifications/SPECIFICATION.md),
  [the roadmap](../ROADMAP.md) and applicable domain contracts first. Inspect
  implementation only to establish constraints and current behavior, not to
  treat existing code as the intended design.
- Update the existing authoritative document where the requirement belongs.
  Put observable scenarios in
  [BEHAVIOR.md](../specifications/BEHAVIOR.md); add a focused delivery contract
  under `docs/specifications/` only when it needs a separate scope. Link shared
  rules instead of copying them into every feature specification.
- Keep roadmap status in its current-status table and execution evidence in
  `progress/`. Specifications describe stable requirements, not work logs,
  approval history or claims of completion. Keep unapproved drafts and approval
  evidence in the conversation, issue or session workspace.
  In default local mode, use assigned `.agent-work/` records for drafts and
  approval evidence under [local workflow guidance](./LOCAL-WORKFLOW.md);
  supplied issue text does not authorize a remote issue lookup.

## A complete specification

Use the following as a checklist, not a mandatory new file or fixed template:

- **Intent and traceability:** identify the original request or issue, the user
  outcome and relevant roadmap slice and existing contracts.
- **Scope:** state included behavior, exclusions, prerequisites and the bounded
  increment. Refining one increment does not redefine its parent slice as done.
- **Behavior:** define meaningful inputs, outputs, defaults, constraints and
  important state transitions. Include applicable ownership, invalid/unresolved
  states, retention, interruption and compatibility behavior.
- **Acceptance:** give criteria stable identifiers within the specification,
  with concrete examples and observable expected results. Include important
  success, error and edge cases. Use measurable bounds and output shapes where
  needed rather than labels such as "correct", "fast" or "user-friendly".
- **Evidence and decisions:** cite independently established rules evidence for
  mechanics, label assumptions and list unanswered decisions. A test expectation
  derived only from current implementation is not independent rules evidence.

Specify technical contracts when required for observable interoperability;
leave internal classes, project layouts and algorithms to the implementation
proposal unless an existing architectural requirement constrains them.

## Decision triage

Before asking the requester, classify each open item against the original
request, applicable approved requirements and available evidence:

| Item | Owner and next action |
| --- | --- |
| Evidence gap: current fields, consumers, accepted inputs or failure behavior | The relevant specialist investigates and returns evidence plus a recommendation. Missing evidence alone is not a requester decision. |
| Technical choice within the requested scope: shared-model boundaries, registration shape, lookup implementation or test-fixture design | The implementation specialist proposes the smallest adequate design; the architect independently reviews it where required. The specification states observable outcomes, not a menu of internal designs. |
| Behavior already directed by the request or approved requirements | The author records the applicable direction and its evidence in the draft; ask for approval of the draft rather than repeating the same decision as a question. |
| Consequential ambiguity or conflict: incompatible requirements, changed acceptance, persisted format, gameplay, scope or permissions | The requester decides after specialist investigation identifies the concrete alternatives and consequences. |

For a behavior-preserving refactor, carry forward observed behavior at each
affected entry point, including intentionally different validation scopes.
Extract checks whose meaning and applicability actually match; uniform
validation is not implied by shared ownership. Keep an existing implementation
gap separate from this increment. If that gap conflicts with an applicable
requirement and prevents the requested outcome, identify the conflict and
escalate it rather than silently preserving or repairing it.

Specialists may choose isolated, test-only, non-gameplay fixtures to prove a
required extension point; this is verification design, not new product scope.
An empty fixture proves empty-content loading, not successful registration and
interpretation of a declaration. Match evidence to the actual requested outcome.
Escalate a fixture only if it changes product behavior or exceeds permissions.

Return expert questions through the orchestrator with the missing evidence,
assigned specialist and completion condition. Request a bounded follow-up for
conflicting or incomplete findings; if evidence remains unavailable, report
that specific blocker rather than asking the requester to guess technical facts.
Keep detailed investigation in specialist reports and reference it from the
draft. Preserve requested outcomes when refining criteria.

A requester question is ready only when it identifies the conflicting or
missing requirement, concrete affected inputs and before/after consequences,
the specialist recommendation, and why the existing request cannot decide it.
Batch related consequential questions through the available user-question
tool. Once those are resolved, present an exact approval-ready draft with a
short TL;DR of deliverable, exclusions and any behavior changes. Technical
proposal work remains a separate architecture gate.

### Triage examples

- Catalog and direct loading require different metadata: document the
  compatibility profiles and propose shared checks where applicable; ask only
  if achieving the extraction requires a specific acceptance change.
- A one-Ruleset-per-pack requirement conflicts with observed mixed-owner
  acceptance: investigate which boundary the increment must enforce. If both
  enforcement and preservation are required there, present that exact conflict
  to the requester; do not infer permission for a format redesign.
- TEST has no declarations but registration must be demonstrated: propose
  isolated test-only success and rejection fixtures. Do not weaken the
  criterion to empty loading, or require the requester to invent a mechanic.
- Choosing a dictionary versus an index wrapper: justify the choice from real
  consumers and required duplicate/lookup behavior in the technical proposal.

## Approval and handoff

1. Apply decision triage before escalating consequential ambiguity. In
   coordinated work, the orchestrator routes expert investigation and obtains
   only the remaining requester decisions; specialists report back rather than
   spawning their own agents.
2. Present the exact draft for explicit requester approval. Existing approved
   requirements may be reused without creating another specification or
   requiring repeated approval of unchanged behavior. For a behavior-preserving
   refactor, reference existing requirements and identify preserved contracts.
3. After approval, persist the assigned changes and hand off the request,
   criterion identifiers, authoritative document paths and approval evidence.
   Implementation specialists prepare technical proposals; apply the separate
   [architecture review gate](./ARCHITECTURE-GUIDANCE.md#independent-architecture-review)
   when required. Product approval does not waive that gate.
4. If implementation reveals a material requirement change, return it to the
   author and requester before implementing that changed behavior. QA verifies
   the approved criteria against the delivered snapshot; neither implementation
   nor QA may silently rewrite acceptance criteria to match existing code.
