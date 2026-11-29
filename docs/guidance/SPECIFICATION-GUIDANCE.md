# Specification guidance

Use this guidance when turning an issue or user request into requirements,
refining a roadmap slice or changing an agreed specification. Specification
writing defines the intended outcome; implementation proposals describe how
to achieve it. Neither substitutes for the other.

## Ownership and document placement

- [starlights-specification-author](../../.github/agents/starlights-specification-author.agent.md)
  owns request refinement and product requirements. Specialists decide
  reasonable alternatives within the request; an independent specification
  reviewer approves the exact draft. The author does not self-approve.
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
  For broad requests, use the planner's preliminary user-story hierarchy as
  input; reconcile it against the original request and any approved requirements.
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
  For a bundled Ruleset, use the [pdf skill](../../.agents/skills/pdf/SKILL.md)
  to inspect the local PDF under `assets/rulesets/<Ruleset>/` when available.
  Record the source, PDF page numbers, extraction method and verifier execution
  for material claims; distinguish direct extraction from reliance on another
  specialist's evidence. Use the structured evidence record and checker in
  [local workflow](./LOCAL-WORKFLOW.md#gates-and-local-delivery). Missing
  tools or permissions are evidence blockers, not permission to install or
  retrieve dependencies.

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
| Behavior already directed by the request or approved requirements | The author records the applicable direction and its evidence in the draft. |
| Reasonable product or technical alternatives within the requested scope | Specialists choose and document a justified option; independent review evaluates the decision. |
| Unresolved conflict, missing essential evidence, out-of-scope change or permission | Investigate with specialists first. If safe progress still requires a requester decision or permission, report the concrete blocker and recommendation. |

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

A requester question is ready only when it identifies a real blocker, concrete
consequences, the specialist recommendation and why agents cannot resolve it
within scope and permissions. Batch related blockers through the available
user-question tool. Technical proposal work remains a separate architecture gate.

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

1. Apply decision triage. The orchestrator routes specialist investigation and
   escalates only blockers that cannot be resolved within scope and permissions.
2. Before handoff, the author checks the draft against the complete
   specification checklist: trace each requested outcome to observable
   acceptance, exercise success and edge cases, reconcile contradictions,
   and confirm source provenance and explicit unresolved decisions. Correct
   defects and report any evidence blockers. This self-check is not approval.
3. The author records the exact draft and its revision. An independent
   `starlights-specification-reviewer` approves or rejects that exact draft,
   with evidence and decision rationale. Route rejections to the author and
   re-review; a missing reviewer or unresolved rejection is a blocker.
   Existing approved requirements may be reused without repeated approval.
4. Record approval and reconcile it using
   [local workflow guidance](./LOCAL-WORKFLOW.md), then persist assigned
   requirements and hand off criteria and evidence. Apply the separate
   [architecture review gate](./ARCHITECTURE-GUIDANCE.md#independent-architecture-review)
   when required.
5. If implementation reveals a material requirement change, return it to the
   author for a revised draft and independent review before implementing.
   Escalate only if it cannot be resolved within scope or permissions. QA
   verifies the approved criteria and may not rewrite them to match the code.
