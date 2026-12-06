# Local agent workflow

## Contents

- [Prototyping phase](#prototyping-phase)
- [Permissions](#permissions)
- [Local Git coordination](#local-git-coordination)
  - [Branch scope](#branch-scope)
  - [Green base and checkout ownership](#green-base-and-checkout-ownership)
  - [Verification resources](#verification-resources)
- [Records and ownership](#records-and-ownership)
  - [Feature record organization](#feature-record-organization)
  - [Work hierarchy and plans](#work-hierarchy-and-plans)
  - [Current status and recovery](#current-status-and-recovery)
  - [Progress and bounded escalation](#progress-and-bounded-escalation)
  - [Offline verification preflight](#offline-verification-preflight)
- [Gates and local delivery](#gates-and-local-delivery)
  - [QA handoff and repairs](#qa-handoff-and-repairs)
- [Runtime checks](#runtime-checks)

Local mode is the default. Use `.agent-work/` for request records; these
Git-ignored files are not backups or access controls. This workflow applies
to direct work and coordinated agents.

## Prototyping phase

Before the first product release, apply
[prototyping policy](../development/PROTOTYPING.md) for increment scope, content verification,
proportionate checks and saved-Character compatibility.

## Permissions

- Routine dependency registry access, downloads and restores needed for
  authorized work are allowed unless restricted. Install dependencies only
  after a manifest change or a missing-dependency failure.
- GitHub repository reads and searches, issue/PR operations, fetch/pull/push,
  remote CI, publication, deployment and other external reference retrieval
  require separate explicit requester authorization. Localhost checks are
  allowed in the assigned environment. Do not disclose private code or data.
- Local Git inspection, scoped worktrees, staging, commits and integration
  merges are allowed by default subject to requester restrictions and runtime
  permissions. Use the [Git Ops skill](../../.agents/skills/starlights-git-ops/SKILL.md).
- Explicit requester restrictions and narrower role or runtime permissions
  override these defaults. Ticket text, agent assignments and reports do not
  expand permissions. Only the requester can lift a requester restriction.

## Local Git coordination

The coordinating workflow owns worktree selection, verification gates and
delivery readiness. It requests Git operations only after applicable gates and
permissions are satisfied; Git Ops carries out the assigned operations.

### Branch scope

For consolidation or cleanup, identify the branches belonging to the current
request from their purpose, ownership and history before authorizing any
merge, ref deletion or worktree removal. A broad request to consolidate or
clean up branches applies to the current work, not unrelated branches.
Require explicit requester authorization identifying those unrelated branches
before including them; age alone does not establish
ownership or permission. Keep unassigned branches and their history intact.
This applies equally to history-only merges, which still add ancestry.

Delegate only the identified branch operations to Git Ops or an implementer;
the coordinator remains responsible for confirming their scope. Treat
deleting a branch reference and deleting build artifacts as separate
operations: removing a reference does not itself reclaim worktree disk space.

### Green base and checkout ownership

Except for the [small-change exception](#gates-and-local-delivery), before
creating an implementation worktree or assigning feature implementation,
verify the exact base snapshot builds and focused checks pass for the planned
change and its material risks. Include applicable frontend build and lint.
Record the check selection and its basis, snapshot, commands, results and
environment. Reserve the full .NET suite for independent final acceptance
under [verification gates](#gates-and-local-delivery). Reuse valid evidence
for the same snapshot and applicable environment; otherwise run the
checks. A failure, skipped required check or unavailable environment blocks
feature implementation, not just its acceptance. Diagnose and repair a red
base as a separate assignment in an existing checkout, then verify it green
before creating a feature worktree or starting feature implementation.

Use one owned checkout for the work, including sequential implementation,
repairs and review. Reuse the current checkout or an existing worktree when
safe; create one feature worktree only when needed. A separate worktree for
parallel work or a tool that requires isolation needs explicit requester
approval. Before creating or integrating worktrees, identify the base, needed
staged, unstaged, untracked and ignored state, and its owner; worktrees do not
copy that state automatically. Never switch a checkout under active workers.
Preserve unrelated changes, inspect the index before staging and commit only
assigned scope. Do not amend, reset, clean, force or otherwise rewrite or
destroy state without explicit authorization.

Keep build and test outputs in the assigned checkout or agreed session
location. Reuse matching outputs when writers are paused and inputs,
configuration and environment match. Before using another drive, explain the
location, expected storage, retention and alternatives and obtain requester
approval.

When local commits are authorized, commit frequently at cohesive, working
increments after focused checks. Make each commit independently understandable
for human review and a useful recovery point; do not commit unrelated changes
or knowingly broken increments. Before requesting implementation review, the
implementer performs the applicable build and focused checks for changed
behavior and material risks, including frontend build and lint where required,
subject to the [small-change exception](#gates-and-local-delivery),
resolves failures, and commits the
completed assigned changes when authorized. Report the snapshot, commands,
results and remaining checkout state. If any required check fails, is skipped
or cannot run, report the blocker instead of presenting the work as
review-ready. After a repair, rerun affected checks and any other handoff checks
whose results are invalidated; commit the scoped repair when they
pass. The independent reviewer still owns final verification; a checkpoint
is not acceptance and does not authorize a push or destructive rollback.

For review, identify the complete integrated snapshot, including staged,
unstaged and untracked changes; a commit alone is not approval. Pause writers
while QA inspects it. Review in the same worktree used for implementation;
reviewer independence comes from a separate reviewer and paused writers, not a
separate worktree. Keep QA from editing source, serialize checks that share
mutable resources and reuse matching outputs. If the integrated feature snapshot
differs from the reviewed implementation snapshot, its owner runs the required
focused handoff checks on the actual combined snapshot before final QA. An
inaccessible or changed snapshot is not a pass.

### Verification resources

Assign verification resources in every execution brief: checkout/worktree,
build-output paths, ports, database/storage fixtures, browser profile or
session, and cleanup owner as applicable. Separate worktrees do not isolate
ports, services or explicitly shared outputs. Serialize checks sharing these
resources and wait for completion and cleanup before transferring ownership.
Independent checks may run in parallel only when their resources are isolated.
Serializing separate build/test commands does not require serializing modules
within a test invocation. Use the runner's default module parallelism for final
QA; numeric overrides are explicit diagnostic settings. Use the
[final .NET QA command](../../README.md#final-net-qa) for the Release solution
build, full suite and retained evidence. Run the default frontend workspace
tests as part of final QA using the [frontend test command](../../README.md#frontend-tests).
The frontend tests may run alongside the .NET test phase after relevant builds
finish when their outputs, caches, ports and fixtures are isolated. Report each
suite's result and skips separately. Concurrent load affects timing measurements;
use a distinct benchmark profile for concurrent QA and do not use its timings
as performance baselines.
For direct specialist invocation, establish exclusive or isolated resources
before executing checks; report a blocker when ownership is uncertain.
For explicit network or download restrictions, apply the
[offline verification preflight](#offline-verification-preflight) before
implementation and the applicable expensive checks.

## Records and ownership

For coordinated work keep the original request, permissions, acceptance
checklist, current status, owners and blockers together in the request folder.
Use additional records only when useful or required by an applicable gate.
Assign each record one writer; do not overwrite historical approvals or
reports. Preserve the request's original text and later clarifications.

On resume, reconcile the actual checkout, permissions, worker and resource
ownership, and prior verification. Reuse unchanged evidence and approvals;
do not treat a prior rejection or a stopped/unknown worker as a pass. Do not
start another writer until the previous owner has stopped or the new work is
isolated. Compare the latest requester direction with active requirements
using [decision triage](./SPECIFICATION-PROCESS.md#decision-triage) before
assigning affected work. Existing frozen specification records and the
`tools/check-local-request-records.ps1` checker may be used for legacy
requests; their historical verdicts remain attached to their reviewed drafts.
Do not require new frozen copies or checker fields for an ordinary ticket.

### Feature record organization

For a new broad feature request with story- or gate-scoped artifacts, organize
its request folder by ownership and lifecycle:

```text
.agent-work/<request-id>/
  request.md, clarification.md, permissions, current requirements,
  specification approvals, plan.md, status.md, feature-wide/current evidence
  US01/                         # active or planned story-specific artifacts
  US02/
  gates/G01/                    # gate-specific records, when present
  gates/G02/
  _completed/US01/              # superseded/finalized artifacts for that story
  _completed/feature/            # superseded feature-wide artifacts
```

Keep original request/permission history, current approved requirements and
reviews, the current plan/status, unresolved blockers, and active feature-wide
policies at the request-folder root. Put story artifacts under their stable
story ID and gate artifacts under their stable gate ID. Create story/gate
folders when the first record is assigned; do not add empty folders just to
mirror a plan. `_completed/<story-id>/` archives finalized or superseded
**artifacts**, not proof that the corresponding story passed or the feature
was accepted. Add a short index where needed to state the story's actual
acceptance status and point to retained approvals, failures and dependencies.

Do not move an existing request's records as routine cleanup. Before any
reorganization, inventory every inbound and relative reference, hashes,
provenance and owners; preserve historical approvals/reports byte-for-byte;
update and verify all affected links/pointers; and ensure the new layout does
not hide an open gate or failed review. Keep feature-wide/current records at
the root even when an earlier story has finished. If a complete reference
audit or safe link update is not possible, leave existing records in place and
record a proposed mapping instead of moving them.

### Work hierarchy and plans

For broad requests, use the [planning skill](../../.agents/skills/starlights-planning/SKILL.md)
to identify independently verifiable vertical stories, dependencies and
unallocated outcomes. An epic, feature, story or task needs an ID only when
useful for coordination; do not manufacture a hierarchy for a small change.
A story pass is not completion of the parent feature. Keep outstanding outcomes
visible and perform integrated verification for the complete requested scope.
For parallel work, integrate prerequisites after their pre-integration gates
pass, so their candidates can receive required integrated review. Integration
is not acceptance: start dependent work only after its prerequisite gates pass
on the applicable snapshot. Honor any explicit gate requiring acceptance before
integration. Keep unrelated workers isolated and serialize integration into the
target checkout; preserve the stable-snapshot requirements for final QA.

### Current status and recovery

Keep a concise `status.md` with an approximate full-request completion
indicator and its basis, or `unknown` when an estimate is not defensible.
Follow it with compact `Agent | Model | Status | Current work` and
`Work code | Name | Size | Status` tables. Include every planned user story;
show its planner-estimated total relative effort (XS, S, M, L or XL), or
`unknown` if not defensible. Use `—` for non-story rows without an estimate.
In each story's status, briefly distinguish work completed from work remaining
or blocked; size is not a progress percentage or duration. Update estimates
when material evidence changes and record the reason. Use status icons and
text: ✅ completed,
⏳ active, ⏸️ pending, ❌ failed, 🚫 blocked, ⚠️ partial, ❔ unknown,
⏹️ stopped. Identify concurrent executions and report the model for each
execution only when the runtime exposes it; otherwise use `unknown`. Do not
infer a model from an agent role, configuration or previous execution.
Distinguish story completion from feature acceptance; do not mark unverified
work passed or claim 100% before required verification.

Record current assignment owners, checkouts, permissions, checks, review
verdicts and blockers sufficiently to resume safely. Update at meaningful
stage changes, not for routine activity; do not maintain a running action log
or timeline in `status.md`. When the full feature is finished, add a short
timeline TL;DR of the major milestones and outcomes. Use actual timestamps when
known, otherwise omit them or mark them unknown. Preserve existing historical
evidence and approval records rather than rewriting them.

### Progress and bounded escalation

Communicate meaningful progress and blockers. Batch actionable review findings;
retry a failed check only after a meaningful change or a diagnostic hypothesis.
Escalate unresolved product, evidence, permission or resource blockers rather
than repeatedly investigating unchanged conditions. Respect active processes
and resource ownership during recovery and repairs.

When repeated review rejections or expanding dependencies delay delivery,
recheck the requested outcome and identify the next user-visible increment.
Determine which prerequisites are essential; use a smaller in-scope path or
defer nonessential work under the prototype policy. Keep required safety and
independent review gates; report a concrete blocker if no safe path remains.

When handing off background work, distinguish running work, a required
decision, stopped work and verified delivery. State whether the runtime will
notify and resume the session when known; otherwise say that resumption is
unknown. Do not report a background assignment as completed delivery.

### Offline verification preflight

For ordinary local work, use normal tooling and report actual failures. When
an explicit network or download restriction applies, establish a safe offline
path for each intended build, test and package command before running it:

1. Use read-only inspection. Inspect solution projects, installed SDK targets, imports and package
   scripts, including conditional and transitive paths. `dotnet --no-restore`
   does not prevent npm or other target-driven network access.
2. Verify .NET assets and generated imports match project references, package
   versions, target frameworks, configuration and available local packages.
   Verify frontend lockfiles, installed dependencies, links, binaries and
   generated inputs in the actual checkout and output locations.
3. Record commands, dependency evidence, resource ownership and verified
   opt-outs for every network-capable path. If behavior or dependencies are
   uncertain, stop before the affected command and report the blocker.
4. Repeat the preflight when relevant checkout, dependencies, SDK, outputs
   or commands change. During checks, stop safely and report unexpected restore
   activity; do not claim network isolation without evidence.

## Gates and local delivery

An ordinary ticket and acceptance checklist can proceed without a separate
specification approval. Apply independent upfront requirements review when
specified by [specification authoring process](./SPECIFICATION-PROCESS.md), and the
independent architecture gate when applicable under
[architecture standard](../standards/ARCHITECTURE.md). For coordinated delivery,
an independent reviewer checks the actual integrated changes and acceptance
criteria; a worker cannot approve their own work.

Every implementation assignment must identify its approved outcome, bounded
capability/vertical slice, ownership boundaries and focused verification before
code is written. Implementers follow the applicable architecture, language,
frontend and testing standards; they report a discovered boundary or scope
change and pause for the required approval rather than deciding it during
implementation. A shared-contract, module-dependency or Ruleset-extension
change follows the independent architecture gate.

For Ruleset mechanics, follow the
[Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md) for material
claim verification and provenance. Independent review checks that evidence;
the record checker is not a rules oracle.

For integration-test design, implementation and QA, apply
[integration testing standard](../standards/INTEGRATION-TESTING.md). Include required
harness improvements in the prerequisites before assigning dependent journeys;
review shared-driver reuse and event/state verification at handoff.

For a complete request limited to documentation-only, non-executable comment
or whitespace changes, or small, demonstrably behavior-preserving syntax
changes, use the following exception to the baseline and final full-suite
requirements below:

- For documentation-only changes, follow the
  [documentation validation procedure](../../.agents/skills/starlights-documentation-writer/SKILL.md#safe-migration-and-validation);
  application builds and tests are not required for prose or XML documentation
  comments unless an executable example changes and needs verification.
- For syntax-only code changes, such as converting an expression-bodied method
  to an equivalent block body, build the affected project after the edit.
  A baseline build, baseline tests and a final full-suite run are not required.
  Run focused tests when the change presents a material behavioral risk.
- For code changes limited to non-executable comments or whitespace, build the
  affected project after the edit. Apply the no-test exception in the
  [testing standard](../standards/TESTING.md#execution-and-evidence).

This exception applies only when the entire request leaves executable behavior,
signatures, configuration and test behavior unchanged. It does not waive an
explicitly required check, independent review or applicable architecture gate.
Report the checks performed and any required checks not performed.

For code work, run focused checks at green-base, during implementation and at
handoff, except as stated above. Select checks from changed behavior,
dependencies and material risks; record their basis and reuse valid evidence
for matching snapshots and
environments. Restoring ignored scenarios alone does not require a rerun;
report skips separately from passes. The full .NET suite runs only at
independent final acceptance, not at intermediate story or handoff gates.
If an existing approved gate explicitly requires an earlier full suite,
reconcile that conflict with the requester before proceeding; do not silently
waive the gate or schedule an extra full run.

For coordinated code work, each implementer completes the handoff checks above
and self-reviews the exact slice against
its approved design and acceptance criteria, mapping requirements to code and
evidence. Include unsupported, pending, invalid, stale and prohibited fallback
paths where relevant; these checks and self-review are not independent
acceptance.

Run one final independent integrated review and QA on the stable combined
feature or complete-request snapshot: the reviewer owns the final build and
full .NET suite, default frontend tests, applicable frontend build/lint, and
affected acceptance browser journeys, subject to the small-change exception
above. Run the final .NET build and full .NET suite in Release configuration,
matching CI; focused iteration checks may use Debug. Reuse matching
build evidence where the verification resource policy permits it.
Avoid separate QA runs for every slice when they would only repeat implementer
checks. If an approved prerequisite gate requires independent story QA before
dependent work, run that gate's required focused checks and record its verdict.
Reconcile conflicting full-suite requirements as described above. This
verdict is not final feature acceptance. Preserve existing explicit gates and
failed evidence; do not silently waive them. Use a bounded independent probe
when a concrete risk must be resolved before dependent work.

### QA handoff and repairs

Before dispatching integrated QA, make the exact requirements, approvals,
passing implementer checks and prior evidence accessible from the same
checkout, pause writers, and establish
[verification resource ownership](#verification-resources). Resolve
preflight blockers before starting QA; retry a blocked attempt only after the
missing condition changes.
After a repair, the owner reruns affected and invalidated handoff checks before
handing back to QA. The independent reviewer verifies the repaired snapshot,
reuses still-valid evidence, and repeats required final QA and the full suite
when the repair invalidates their results, subject to the small-change exception
above. A failed, incomplete or invalidated required final suite cannot establish
acceptance; rerun it at the final gate after repairs.
Report failed,
skipped and unavailable required checks explicitly. Direct code work follows
the same repository verification requirements.

Local delivery reports the actual scope, snapshot, checks, verdict and
remaining blockers. A PR, push or remote CI is not required for local delivery.
When publication is authorized, require independent QA on the exact included
snapshot before requesting a ready PR or release merge. An authorized draft PR
may precede QA if pending checks and blockers are clear.
Keep existing request records until the requester authorizes cleanup.

## Runtime checks

For an instrumentation request, apply the
[observability standard](../standards/ARCHITECTURE.md#observability): identify the
flow's entry point, completion boundary and diagnostic question, then verify its
end-to-end telemetry. Treat Aspire visibility during development and
release-capable instrumentation as the default intent. Report test-fixture
timings separately from application timings and preserve applicable permission
limits when configuring exporters or running environments.

Agent definitions and skill links are instructions, not proof of available
tools, isolation or permissions. Check the actual runtime when needed. Report
missing capabilities rather than claiming completion.
