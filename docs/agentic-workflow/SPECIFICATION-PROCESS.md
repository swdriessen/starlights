# Specification authoring process

## Contents

- [Ownership and document placement](#ownership-and-document-placement)
- [A complete specification](#a-complete-specification)
- [Decision triage](#decision-triage)
  - [Triage examples](#triage-examples)
- [Review and handoff](#review-and-handoff)

Follow this process when turning an issue or user request into requirements,
refining a roadmap slice or changing an agreed specification. Specification
writing defines the intended outcome; implementation proposals describe how
to achieve it. Neither substitutes for the other.

## Ownership and document placement

- The orchestrator or assigned implementer uses
  [starlights-specification](../../.agents/skills/starlights-specification/SKILL.md)
  to refine requests and product requirements. A ticket and a short observable
  acceptance checklist are sufficient for ordinary work. Specialists decide
  reasonable alternatives within the request. When upfront review is required,
  an independent reviewer reviews the identified draft; the author does not
  self-approve.
- Read [the specification](../specifications/SPECIFICATION.md),
  [the roadmap](../ROADMAP.md) and applicable domain contracts first. Inspect
  implementation only to establish constraints and current behavior, not to
  treat existing code as the intended design.
- Update the existing authoritative document where the requirement belongs.
  Until approved BDD feature files cover a behavior, put its observable
  scenarios in [BEHAVIOR.md](../specifications/BEHAVIOR.md). Once introduced,
  approved feature files own their normative scenarios; keep BEHAVIOR.md as
  context and an index that links to them rather than duplicating acceptance
  criteria. Add a focused delivery contract under `docs/specifications/` only
  when it needs a separate scope. Link shared rules instead of copying them
  into every feature specification.
- Keep roadmap status in its current-status table and execution evidence in
  `progress/`. Specifications describe stable requirements, not work logs,
  approval history or claims of completion. Keep unapproved drafts and approval
  evidence in the conversation, issue or session workspace.
  In default local mode, use assigned `.agent-work/` records for drafts and
  approval evidence under [local workflow](./LOCAL-WORKFLOW.md);
  supplied issue text does not authorize a remote issue lookup.

## A complete specification

Use the following as a checklist, not a mandatory new file or fixed template:

- **Intent and traceability:** identify the original request or issue, the user
  outcome and relevant roadmap slice and existing contracts.
- **Scope:** state included behavior, exclusions, prerequisites and the bounded
  increment. Refining one increment does not redefine its parent slice as done.
  For broad requests, use the preliminary user-story hierarchy as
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
  Use [starlights-ruleset](../../.agents/skills/starlights-ruleset/SKILL.md)
  for Ruleset mechanics, content semantics, local source inspection and the
  required claim-to-source provenance. The author supplies the evidence;
  the independent reviewer assesses it under
  [local workflow](./LOCAL-WORKFLOW.md#gates-and-local-delivery).
  Missing tools or permissions are evidence blockers, not permission to install
  or retrieve dependencies.

Specify technical contracts when required for observable interoperability;
leave internal classes, project layouts and algorithms to the implementation
proposal unless an existing architectural requirement constrains them.

## Decision triage

Before resuming or assigning work, compare the latest requester direction with
the active acceptance criteria and identify the included and excluded
outcomes. Reconcile a clear change in direction with the affected requirements
and apply the review criteria below. If a material conflict or ambiguity cannot
be resolved from the request and evidence, ask one focused question before
assigning the affected work. Preserve historical approvals for their original
scope; they do not override a later requester decision.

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

## Review and handoff

Check the request against the acceptance checklist and applicable existing
requirements. For an ordinary ticket, proceed with implementation and have
the independent final reviewer check the criteria against the original request.

Obtain independent upfront requirements review before implementation when a
change affects authorization or sensitive data, risks loss or incompatibility
of persisted data, introduces or changes Ruleset mechanics, or resolves
consequential ambiguous or conflicting product requirements. A reviewer who did
not author the draft checks its scope, acceptance and evidence; record the
identified draft, author, reviewer, verdict and findings. An unresolved
rejection or unavailable reviewer blocks that work. Reuse unchanged approved
requirements and evidence. Ask the requester if an essential product decision
or permission remains unresolved; review cannot supply that authorization.

If requirements materially change, update the checklist and use the same
criteria to decide whether upfront review is needed. Preserve original intent
and do not silently relax acceptance to match code. Persist stable requirements
in the authoritative documents when they change. Apply the separate
[architecture gate](../standards/ARCHITECTURE.md#independent-architecture-review)
where required.
