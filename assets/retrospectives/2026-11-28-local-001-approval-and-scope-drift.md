# Retrospective: local-001 approval records and architecture scope drift

Date: 2026-11-28

## What happened

Local request `local-001` passed specification refinement, proposal review,
implementation, QA, a QA-driven repair, architecture re-review, and final QA.
The implementation initially added an exact catalog lookup that the approved
architecture explicitly prohibited as a fabricated need. Independent QA found
the deviation. The repaired snapshot passed final QA.

The local approval chain also temporarily reported conflicting status:
`status.md` and the proposal recorded requester approval, while
`specification.md` retained unapproved-draft wording.

## What went wrong

The implementation and orchestrator handoffs did not keep approved records and
approved responsibility boundaries synchronized across all stages.

Approval ownership was split across status and specification records without a
consistency check. The specification remained stale after the requester
approved it. Architecture review also identified that the catalog should not
create lookup only to demonstrate reuse, but the implementation did so before
independent QA detected it.

## Evidence

- The [original QA review](../../.agent-work/local-001/qa-review.md) identified
  the artificial catalog lookup as `QA-01`.
- The [architecture review](../../.agent-work/local-001/architecture-review.md)
  explicitly prohibited adding lookup solely to fabricate a need.
- The repaired [QA re-review](../../.agent-work/local-001/qa-review.md) verified
  that the catalog lookup was removed and that the final snapshot passed.
- [Status](../../.agent-work/local-001/status.md) recorded approval while the
  specification draft retained conflicting wording until it was corrected.
- [Architecture guidance](../../docs/standards/ARCHITECTURE.md) requires
  implementing only approved scope and renewed review for material design
  changes.
- [Local workflow guidance](../../docs/agentic-workflow/LOCAL-WORKFLOW.md) requires
  approval evidence to be recorded against the exact draft or proposal revision.

## Candidate improvements

1. Add a deterministic local-record consistency check that verifies an approved
   specification's status in `status.md`, approval transcript, and specification
   heading/reference agree on the effective revision. Run it after specification
   approval and before implementation handoff.
2. Add an architecture-diff gate for implementation QA: the implementation
   specialist must report the exact changed responsibilities and the reviewer
   must compare them with the approved proposal. Added responsibilities or
   compatibility changes are a fail until the proposal is re-approved.
3. Strengthen the architecture and QA specialist briefs to require a complete
   source diff when implementation exists. Earlier evidence from a proposal or
   implementation report is insufficient for approval of the stable snapshot.
4. Add `npm run lint` to the development build workflow. It is already a
   repository script, but the workflow currently runs restore, build, frontend
   build, and tests without lint. This is not specific to the QA-01 bug, but
   closes an existing frontend guardrail gap.
