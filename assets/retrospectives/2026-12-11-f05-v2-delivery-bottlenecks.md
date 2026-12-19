# F05-v2 delivery bottlenecks

## What happened and impact

The requester reported approximately nine hours of work without feature
completion. Exact active work time and the time spent in each phase are
unknown. This session produced reviewed partial increments, but the
F05-v2 feature and its authored progression slice remained incomplete at
the latest inspected checkpoint.

The latest recorded D&D suite had 133 passing tests and two failing
retained-edit tests. The solution built, but version 2 state was still
intentionally blocked and the real retained-owner journey was unfinished.
Those are checkpoint results, not current live status or final acceptance.

## Evidence and analysis

- The original request called for generic building blocks and step-by-step
  progress. The eventual plan includes two XL stories before the final
  content-only Barbarian story; the US02b slice combines a new content
  contract, calculation, persistence, API, UI, and real integration.
  See the local, nonportable [plan](../../.agent-work/F05-v2/plan.md)
  and [US02b proposal](../../.agent-work/F05-v2/US02b-proposal.md).
- Independent review reproduced a real issue: changing an ability can make
  the class's HP Grant unavailable, but the saved-entry validator rejects
  the edit instead of retaining the choice and gains. See the local,
  nonportable [repair review](../../.agent-work/F05-v2/US02b-second-repair-review.md).
  Active graph ancestry alone cannot validate a dormant owner. This is a
  real design constraint, not merely review paperwork.
- The attempted repair expanded to versioned typed ancestry, pre-edit
  legacy associations, collision masking, receipt validation, and atomic
  conversion. Those protections address the chosen persistence and trust
  boundary. The v1 format originated in the incomplete current increment;
  no absence of saved data was established. The
  [prototype policy](../../docs/development/PROTOTYPING.md) exempts old
  pre-release builds from migration but still protects current-increment
  data and forbids destructive resets. The legacy-baseline design was
  independently approved; its implementation and acceptance remain open.
  See the local, nonportable
  [requirements review](../../.agent-work/F05-v2/US02b-dormant-owner-requirements-baseline-review.md).
- Multiple consecutive implementer continuations reported foundation or
  guard changes while the same two end-to-end tests remained red. The
  coordinator repeatedly resumed the same assignment instead of resetting
  it around a completed vertical outcome. This is an observed coordination
  failure; the individual preparatory edits may still be necessary. See the
  local, nonportable [transaction checkpoint](../../.agent-work/F05-v2/US02b-transaction-checkpoint.md).
- Multiple proposal and repair reviews were necessary because reviewers
  found concrete contradictions and defects. However, the process repeatedly
  refined and re-reviewed large proposals before proving the smallest
  complete path. Review count alone does not establish that a specific
  gate was unnecessary or quantify its cost.
- The local, nonportable [status record](../../.agent-work/F05-v2/status.md)
  was stale when inspected: it still described an earlier addendum as under
  review, although later reviews had approved a revised design and
  implementation had continued. This impedes recovery and makes progress
  harder to assess.
- CI already runs the solution build and tests plus frontend build and lint:
  [development workflow](../../.github/workflows/development-build.yml).
  No missing generic CI guardrail explains this failure; the two focused
  regression tests already expose the remaining behavior. Time by tool,
  review, or agent execution is unavailable, so no numerical attribution
  or estimated savings is claimed.

## Candidate improvements

### 1. Reset around one verifiable user journey

- **Proposal:** At the next checkpoint, map the remaining work to the
  smallest useful create, edit, save, reopen, and restore journey. Identify
  indispensable persistence and safety prerequisites separately from
  generic extensions and later stories. Apply the existing prototype and
  requirements processes before deferring anything; keep independent
  reviews and data safety.
- **Rationale:** US02b spans several layers while remaining a prerequisite
  for later Fighter and Barbarian work. A narrow, actually runnable
  increment is a better progress measure than completed foundations.
- **Verification:** Record the journey, exact acceptance test, essential
  prerequisites, and explicitly owned follow-ups before implementation.
  Compare the next assignment's delivered outcome with this checkpoint;
  do not infer a time saving without comparable timing evidence.
- **Outcome:** Applied to the
  [planning skill](../../.agents/skills/starlights-planning/SKILL.md):
  early slices identify an observable outcome, acceptance scenario, essential
  prerequisites, owned follow-ups and any reason further splitting is unsafe.
- **Outcome evidence:** Instruction and scenario walkthrough validation;
  no live agent execution or time saving measured.

### 2. Bound repeated partial continuations

- **Proposal:** For a complex repair, assign a concrete vertical completion
  criterion and a bounded checkpoint budget. If consecutive continuations
  leave that criterion unchanged, stop adding scaffolding and identify the
  exact missing call chain, choose a smaller independently usable slice, or
  report a concrete blocker. The coordinator should enforce this existing
  progress guidance rather than merely resend the same assignment.
- **Rationale:** Several continuations passed isolated checks while the
  same two retained-edit tests failed. Passing foundations did not close the
  observed defect.
- **Verification:** In a future repair, record the starting failing test,
  each meaningful change, and whether the same test passes or a specific
  new blocker is identified. Check that the process does not waive negative
  cases or transaction and receipt safeguards.
- **Outcome:** Applied to the former orchestrator agent:
  two continuations with the same failing or unverified scenario trigger a
  reassessment before another continuation. The former implementer agent
  reports incomplete checkpoints against the targeted scenario. Assignments
  now connect the production path through the journey's acceptance check;
  essential standalone prerequisites retain a verifiable result and link
  to the journey they unlock. On 2026-12-19 both agents were merged into a
  single, rewritten
  [implementer](../../.github/agents/starlights-implementer.agent.md); the
  reassessment rule moved to
  [bounded escalation](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  and incomplete checkpoints became
  [stop packets](../../docs/agentic-workflow/HANDOFF.md#stop).
- **Outcome evidence:** Instruction and scenario walkthrough validation;
  no live agent execution or time saving measured.

### 3. Decide compatibility at the increment boundary

- **Proposal:** At design start, explicitly classify persisted state as
  current-increment, older-build, or unknown; identify required lifecycle
  behavior and a safe failure boundary. Review that classification before
  adding migration or compatibility machinery. Never infer that user data
  is absent, or authorize deletion or reset.
- **Rationale:** The uncommitted v1 state was treated as current-increment
  data, leading to a substantial legacy-baseline design. A deliberate early
  boundary might avoid unnecessary migration work, but the evidence does
  not establish that this particular protection was dispensable.
- **Verification:** Walk through current-increment save/reopen, an
  unsupported older save, and unknown persisted data against the existing
  policy; independently review material requirement or architecture
  changes.
- **Outcome:** Applied to the
  [planning skill](../../.agents/skills/starlights-planning/SKILL.md):
  plans affecting persisted state classify relevant data and identify
  preservation and visible failure behavior before planning migration.
- **Outcome evidence:** Instruction and scenario walkthrough validation;
  no live agent execution or time saving measured.

### 4. Keep recovery status current and concise

- **Proposal:** Update the existing status record at approval, failed
  review, ownership transfer, and material implementation checkpoints.
  Link the latest authoritative handoff instead of appending a running
  chronology. Include the currently failing observable criterion.
- **Rationale:** The inspected status points to superseded review work
  despite later approvals and implementation. The workflow already requires
  meaningful-stage updates, so this is an execution gap, not evidence that
  another status rule is needed.
- **Verification:** Resume from the status record alone and check its owner,
  current gate, latest handoff, and failing test against the actual paused
  snapshot.
- **Outcome:** Superseded on 2026-12-19. The status record was removed;
  resumable state is `request.md`, Git history and the latest
  [handoff or stop packet](../../docs/agentic-workflow/HANDOFF.md), as set
  out in [records and recovery](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#records-and-recovery).
  Instruction change only; no live resume has been measured.

## Subsequent lesson: execution-limit handoff

The correction implementer reached its execution limit before changing
product code. Although the design was approved and the baseline green, the
coordinator stopped instead of taking over the accepted journey. The local,
nonportable [status](../../.agent-work/F05-v2/status.md) records that
checkpoint; the requester's follow-up identified the avoidable stop. A
worker limit is an execution handoff, not evidence of a product blocker.

- **Outcome:** Applied recovery guidance to
  [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  and the former implementation router skill (removed on 2026-12-19; its
  recovery rule lives in local workflow and the
  [implementer](../../.github/agents/starlights-implementer.agent.md)).
  The coordinator must reconcile ownership and continue when safe, retaining
  the approved outcome and independent gates.
- **Outcome evidence:** Link and scenario walkthrough validation; live
  prevention of future stops and time savings are not established.
