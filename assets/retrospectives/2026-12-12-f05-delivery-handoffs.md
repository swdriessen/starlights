# F05 delivery handoffs and execution

## Contents

- [What happened and impact](#what-happened-and-impact)
- [Evidence and analysis](#evidence-and-analysis)
- [Candidate improvements](#candidate-improvements)
  - [1. Make continuation and ownership actionable](#1-make-continuation-and-ownership-actionable)
  - [2. Carry current restrictions into each handoff](#2-carry-current-restrictions-into-each-handoff)
  - [3. Separate missing review records from missing reviews](#3-separate-missing-review-records-from-missing-reviews)
  - [4. Bound intermediate content and output artifacts](#4-bound-intermediate-content-and-output-artifacts)
  - [5. Keep recovery status current](#5-keep-recovery-status-current)

## What happened and impact

The requester asked for generic class and subclass advancement, initially
including a later content-only Barbarian story. During delivery they reported
waiting two days to use the branch and narrowed the immediate scope: defer
Barbarian, legacy save and content compatibility, advanced corrections and
the full test suite; omit SQL-specific checks; build and exercise the Fighter
journey. The reported waiting time is not a measurement of active agent time.

The reduced Fighter journey eventually passed builds and a real browser
save/reopen check. This was not full F05 acceptance: deferred work, SQL
verification and 20 skipped tests were reported separately. Total active time,
time per phase and a defensible estimate of time saved are unknown.

## Evidence and analysis

- The previous [delivery retrospective](./2026-12-11-f05-v2-delivery-bottlenecks.md)
  already identified repeated partial continuations and recorded instruction
  changes for a vertical journey and execution-limit handoff. The former
  orchestrator agent (merged into the
  [implementer](../../.github/agents/starlights-implementer.agent.md) on 2026-12-19)
  and [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  now contain those directions. Despite this, the coordinator repeatedly
  returned incomplete checkpoints and needed further continuation messages.
  The existing wording is therefore not evidence of effective execution.
- During mastery work, the coordinator reported a conflicting sibling whose
  identifier was its own. The local, nonportable
  [status record](../../.agent-work/F05-v2/status.md) reports no concrete
  concurrent writer at that checkpoint. The record does not establish how
  the identity confusion arose or prove that no external writer could exist.
- The requester excluded SQL-specific checks and optional independent
  acceptance. A later checkpoint nevertheless records two SQLite-backed
  HTTP tests, followed by clarification that SQLite could back the actual
  application journey, not a provider-test matrix. A later optional review
  was blocked solely by a missing approval record, which was subsequently
  recorded; its verdict was not reissued. See the local, nonportable
  [status record](../../.agent-work/F05-v2/status.md). Mandatory independent
  architecture review for applicable shared-contract changes remained in
  force; review findings also exposed real design gaps.
- A prior fingerprint mismatch was resolved by using the same calculation,
  not by fixing product code. See the local, nonportable
  [fingerprint follow-up](../../.agent-work/F05-v2/US02b-fingerprint-followup.md).
  The repository now has a [versioned snapshot tool](../../tools/repository-snapshot.mjs)
  and shared handoff procedure. Its Windows checks did not execute all
  POSIX-specific scenarios; the tool's portability is not established by
  that run.
- Nine intermediate Fighter content resources accumulated during delivery and
  were later removed after ownership, hashes and test dependencies were
  checked. Earlier separate build-output directories also prompted the
  requester to clarify the worktree expectation. The
  [checkout rules](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#green-base-and-checkout-ownership)
  and [MSBuild skill](../../.agents/skills/msbuild/SKILL.md) were updated to
  use one checkout and shared outputs; their future compliance is untested.
- An actual level-10 weapon journey exposed saves taking about 34–36 seconds.
  After a targeted repair, two measured saves took about 2.6 seconds in the
  same local investigation. The local, nonportable
  [status record](../../.agent-work/F05-v2/status.md) documents the runs.
  This supports early representative journey checks, not a general latency
  budget or a claim that review was unnecessary.
- Existing [CI](../../.github/workflows/development-build.yml) runs a solution
  build and unit tests, plus frontend build and lint. The observed handoff
  failures are not evidence that a generic build or lint guardrail is absent.

## Candidate improvements

### 1. Make continuation and ownership actionable

- **Proposal:** At an incomplete handoff, record the remaining production
  step, active writer identity and ownership evidence. Continue directly or
  resume the worker when safe; distinguish the coordinator's own identity
  from another writer. If identity is unavailable, report the uncertainty
  rather than asserting a conflict or assuming an idle checkout.
- **Rationale:** Existing recovery guidance was present, yet repeated partial
  handoffs and a self-identity conflict still interrupted progress.
- **Verification:** Exercise a worker-limit handoff with no writer, a true
  concurrent writer, and an unavailable identity. Expect safe continuation,
  coordination, and explicit uncertainty respectively.
- **Outcome:** Applied on 2026-12-19: sequential work stays with one
  [implementer](../../.github/agents/starlights-implementer.agent.md), and every stop
  writes a [stop packet](../../docs/agentic-workflow/HANDOFF.md#stop) naming
  the commit, held resources and next step. The self-identity cause remains
  uninvestigated; no live run has been measured.

### 2. Carry current restrictions into each handoff

- **Proposal:** Reconcile the latest requester direction with the active
  scope and mandatory gates in a compact handoff: required journey, deferred
  work, permitted fixtures, prohibited checks and review authority. Propagate
  changes to active workers without treating a waived optional gate as
  mandatory or a mandatory architecture gate as waived.
- **Rationale:** Review and SQL directions changed mid-run and were not
  consistently reflected in subsequent work. The prototype and local
  workflow already require scope reconciliation and permission handling.
- **Verification:** Walk through a no-provider-check request with an
  application journey requiring fixture storage, and a self-review request
  involving a shared contract. Confirm that restrictions are honored and
  the required independent architecture gate remains intact.
- **Outcome:** Applied on 2026-12-19: `request.md` holds current
  restrictions and deferrals, updated when direction changes, and each
  [handoff packet](../../docs/agentic-workflow/HANDOFF.md#handoff) carries
  them. No blanket waiver was introduced; no live run has been measured.

### 3. Separate missing review records from missing reviews

- **Proposal:** Before dispatching a required reviewer, confirm that required
  approval records are accessible. If an existing approval record is found
  afterward, reconcile its identity and exact reviewed scope; reuse a
  reviewer when possible and do not invent a new review requirement. Keep
  a blocked verdict and any unverified checks accurately labeled.
- **Rationale:** An optional reviewer found no defect but could not reissue
  its blocked verdict after the missing record was supplied. One-shot
  execution limited the available follow-up.
- **Verification:** Exercise a genuinely absent approval, a recoverable
  missing record, and a changed reviewed snapshot. Only the matching recorded
  approval may be reused; none becomes a review pass by assertion.
- **Outcome:** Applied on 2026-12-19: the verifier returns its verdict in
  the packet and the implementer saves it, so no separate approval record is a
  verification prerequisite. Approvals are reused only for an unchanged
  reviewed revision. The shared snapshot command remains a fallback for
  uncommitted state; commit-based handoff is now the default.

### 4. Bound intermediate content and output artifacts

- **Proposal:** At assignment start, identify the intended current content
  identity, output paths and cleanup owner. Avoid registering intermediate
  versions as supported content without a preservation need. At handoff,
  identify task-owned, unreferenced intermediate files for scoped cleanup;
  never infer ownership or overwrite an immutable published pin.
- **Rationale:** Nine feature-created content versions and multiple build
  outputs accumulated before the requester clarified the desired workflow.
  Single-checkout and shared-output rules are already documented.
- **Verification:** Use a fixture with one current pin, an intermediate
  task-owned pin, a referenced historical pin and an unknown file. Preserve
  the latter two; only the identified unreferenced artifact is a cleanup
  candidate. Check shared-output commands are serialized.
- **Outcome:** Single-checkout and output guidance applied; artifact-lifecycle
  proposal pending. No unattended deletion is authorized.

### 5. Keep recovery status current

- **Proposal:** Keep one concise current owner, scope, next action and
  blocker summary; link historical records rather than appending new
  sections labeled current. Preserve historical evidence when reorganizing.
- **Rationale:** The earlier retrospective already marked this improvement
  pending. The local status record now exceeds 1,300 lines and contains
  superseded checkpoints alongside the latest result.
- **Verification:** Resume from the summary alone and compare its owner,
  active scope, restrictions and next action with the actual execution and
  latest handoff.
- **Outcome:** Superseded on 2026-12-19: the status record was removed in
  favor of `request.md`, Git history and the latest packet; see
  [records and recovery](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#records-and-recovery).
