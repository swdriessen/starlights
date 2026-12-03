# US02 verification repetition

## What happened and impact

After US02 had been independently accepted, branch-consolidation work caused
additional full-suite runs. One completed baseline rerun took approximately
54 minutes; a later full run of the adapted test changes took approximately
55 minutes. The requester asked for focused checks on changed behavior and
stopped a further full-suite run during restoration of ignored backlog
scenarios. A later focused acceptance run passed 11 tests and skipped 8.
These runs were related to the subsequently removed branch integrations,
not needed to establish the existing US02 acceptance.

## Evidence and analysis

- The [earlier US02 retrospective](../../assets/retrospectives/2026-12-01-us02-worktrees-review-cost.md)
  documents the accepted story, repeated worktree and browser costs, artifact
  location issue, and one approximately 54-minute full suite.
- The current session records the additional completed runs, the stopped
  run, and the request to use focused tests. The stopped run has no final
  result; skips are not passes.
- Guidance at the time required a green base, implementer full handoff checks
  and independent final QA. Those gates can lead to successive full runs; the
  session does not establish a per-test cause for the suite duration or prove
  that any particular test caused the delay.

## Candidate improvements

### VERIFY-01 Avoid redundant checks

- **Proposal:** At each handoff, identify changed behavior and reusable
  evidence before scheduling tests; use focused checks during iteration and
  do not rerun tests solely because ignored scenarios were restored.
- **Rationale:** A restored ignored scenario is not an executed behavior
  change, and repeated equivalent checks add latency.
- **Verification:** Review examples for an ignored-only restoration, a
  changed test and an unchanged reviewed snapshot, while retaining required
  gates and accurately reporting skips.
- **Outcome:** Applied in [local workflow](../../docs/development/PROTOTYPING.md#proportionate-prototype-verification).
- **Outcome evidence:** The guidance now requires a changed-behavior and
  evidence check before scheduling repeated tests.
- **Processing:** Already addressed; retained the existing guidance and made
  ignored-only restoration and skip reporting explicit in the general
  [verification gates](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery),
  rather than limiting them to prototype work.

### VERIFY-02 Full suite only at the final gate

- **Proposal:** Run the full suite only at the absolute final gate, with
  focused checks during implementation and handoff.
- **Rationale:** The requester identified repeated full runs as costly.
- **Verification:** Reconcile this with the existing green-base requirement,
  final-review ownership and the consequences of a failed or changed
  snapshot before changing the policy.
- **Outcome:** Applied with explicit requester approval on 2026-12-02.
- **Outcome evidence:** Updated
  [repository instructions](../../AGENTS.md#verification),
  [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery)
  and the [orchestrator](../../.github/agents/starlights-orchestrator.agent.md),
  [implementer](../../.github/agents/starlights-implementer.agent.md) and
  [reviewer](../../.github/agents/starlights-reviewer.agent.md) instructions.
  Green-base and handoff retain builds and focused risk-based checks.
  Independent final acceptance owns the full suite, including a repeat after
  a failed or incomplete final run or invalidating repairs. Conflicting
  approved prerequisite gates require requester reconciliation.

## Processing validation (2026-12-02)

- Static wording checks passed for ten scenarios: focused green-base and
  handoff, matching-evidence reuse, ignored-only restoration, skip reporting,
  intermediate gates, conflicting legacy gates, independent final ownership,
  failed or incomplete final runs, and invalidating repairs.
- No obsolete intermediate full-suite requirements remained in the five edited
  instruction files; all 69 local file links across the six edited documents
  resolved before adding this validation note.
- These are consistency checks, not live agent behavioral evaluations.
  No application build or tests were run for these documentation-only changes.
  Time savings are unmeasured.
