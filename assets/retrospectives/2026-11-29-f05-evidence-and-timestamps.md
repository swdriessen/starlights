# F05 evidence and timestamp retrospective

## What happened and impact

Local-005 approved specification revision 2 despite unresolved source
details; later local PDF verification found material errors in its base
progression, including missing level-9 and level-13 features, the level-19
choice and an HP minimum edge case. The reported subclass inventory was also
wrong, although revision 2 explicitly treated it as unconfirmed. Its approval
became historical and unusable for implementation. Revision 4 was rejected
for remaining feat and class-context acceptance gaps; revision 5 was
independently approved, but the architecture proposal remains rejected and
implementation blocked. Further source reconciliation and reviews were needed.
See [status](../../.agent-work/local-005/status.md),
[revision 2](../../.agent-work/local-005/_completed/G01/specification-history/specification-revision-2.md),
[revision 4 review](../../.agent-work/local-005/_completed/G01/specification-history/specification-review-revision-4.md)
and [architecture review v2](../../.agent-work/local-005/_completed/G03/US01/architecture/architecture-review-v2.md).

The level-20 attack-count error belonged to the
[revision-1 rejection](../../.agent-work/local-005/_completed/G01/specification-history/specification-review-revisions-1-3.md):
revision 2 stated four attacks, not three. The
[Ruleset report](../../.agent-work/local-005/ruleset-review.md) attributes PDF
verification to a separate QA execution; its author could not independently
extract the PDF. The revision-2 record checker passed, demonstrating record
consistency, not factual correctness of the approved rules.

The requester also identified repeated inaccurate timeline times; missing
actual times were corrected to `unknown` in
[status](../../.agent-work/local-005/status.md). The record does not establish
the cause of every repeated time. Incorrect times weakened coordination
reliability.

## Candidate improvements

- **Bound the work:** Consider independently specified and approved vertical
  F05 stories with observable user journeys and explicit dependencies.
  The [roadmap](../../docs/ROADMAP.md#f05-advance-a-fighter-and-revisit-earlier-decisions)
  spans levels, feats, HP and class-context changes; the
  [architecture review](../../.agent-work/local-005/_completed/G03/US01/architecture/architecture-review-v2.md)
  exposes several distinct persistence and content prerequisites. Smaller
  stories may make review more tractable; do not mark the parent complete
  until its full acceptance is met or scope is explicitly changed and approved.
- **Distinguish review limits:** [Status](../../.agent-work/local-005/status.md)
  stopped automatic proposal retries after the initial and revised proposal
  rejections. [Local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  counts rejected *final integrated* architecture-diff comparisons and QA
  reviews toward its two-rejection limit; it separately limits unchanged
  failure retries. Proposal reviews and prerequisite probes are not stated
  to count as final integrated reviews. Consider clarifying this distinction
  and reviewing whether the stop was overbroad, while still escalating real
  design blockers and requiring a fresh independent approval before
  implementation; the rejected proposal is not approved.
- **Make evidence tools available:** Consider read-only exact-byte hashing
  for reviewers and bounded extraction of local PDFs, with page, method and
  verifier provenance. The [architect](../../.agent-work/local-005/_completed/G03/US01/architecture/architecture-review-v2.md)
  could not hash proposals, and the Ruleset specialist could not extract the
  PDF. Consider atomic archival of approved *and* rejected snapshots and
  reviews under explicit, serialized record ownership, preserving historical
  evidence. These capabilities must retain existing access, ownership and
  no-network restrictions; they do not themselves establish independence or
  source correctness.
- **Capture event times:** Consider recording each transition's actual UTC
  timestamp from runtime/session event metadata, with its source, rather than
  copying another event's time. Fall back to `unknown` when unavailable, as
  [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#current-status-and-recovery)
  already requires.
- **Check provenance as well as consistency:** The
  [record checker](../../tools/check-local-request-records.ps1) checks
  specification revision, approval fields, execution IDs and snapshot hash;
  it does not check rules against source text. Consider structured
  claim-to-source provenance gates, including source pages, extraction method
  and independent reviewer judgment for material mechanics. Automation can
  flag missing evidence, not prove rules are correct.

These are hypotheses and candidate improvements, not new mandatory rules.
The existing [development CI](../../.github/workflows/development-build.yml)
already runs frontend lint; adding it is not a proposed improvement. Local
request records linked above are Git-ignored working evidence, not durable
archives.
