# Local agent workflow

## Contents

- [Prototyping phase](#prototyping-phase)
- [Permissions](#permissions)
- [Local Git coordination](#local-git-coordination)
  - [Green base and checkout ownership](#green-base-and-checkout-ownership)
  - [Verification resources](#verification-resources)
- [Records and recovery](#records-and-recovery)
  - [Work hierarchy and plans](#work-hierarchy-and-plans)
  - [Progress and bounded escalation](#progress-and-bounded-escalation)
- [Gates and local delivery](#gates-and-local-delivery)
  - [Verification tiers](#verification-tiers)
  - [Verification handoff and repairs](#verification-handoff-and-repairs)
- [Runtime checks](#runtime-checks)

Local mode is the default. Use `.agent-work/` only for the
[records the workflow needs](#records-and-recovery); these Git-ignored files
are not backups or access controls. This workflow applies to direct work and
to the [implementer and verifier](./README.md#roles).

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

The implementer owns worktree selection, verification gates and
delivery readiness. It performs Git operations with the
[Git Ops skill](../../.agents/skills/starlights-git-ops/SKILL.md) only after
applicable gates and permissions are satisfied.

### Green base and checkout ownership

Except for the [small-change exception](#gates-and-local-delivery), before
creating an implementation worktree or assigning feature implementation,
verify the affected builds and focused checks for the planned change and its
material risks on the exact base snapshot. Include applicable frontend build
and lint. Report the check selection, basis, snapshot and results in the
first handoff packet; reuse valid evidence or run the checks. A failed, skipped or unavailable affected
check blocks implementation.

An identified pre-existing baseline failure outside the affected checks does
not block implementation when evidence establishes it is unrelated and the
affected builds and focused checks pass. Report the failure and the evidence
for independence in the handoff packet. If either is unknown, diagnose or repair the base before
feature implementation. Do not treat the failure as a pass: a failed,
skipped or unavailable required final check still blocks verified delivery.

For implementer work, use one owned feature worktree and branch for
implementation, integration, repairs and verification. Small direct work may use
the current checkout when safe; a requester may also authorize its use for a
feature. Do not copy the checkout, source tree or project for implementation,
review or verification. Additional worktrees or source copies require
explicit requester approval. Before creating or integrating worktrees,
identify the base, needed staged, unstaged, untracked and ignored state, and
its owner; worktrees do not copy that state automatically. Never switch a
checkout under active workers.
Preserve unrelated changes, inspect the index before staging and commit only
assigned scope. Do not amend, reset, clean, force or otherwise rewrite or
destroy state without explicit authorization.

Use the same owned build and test output paths for implementation and review
in the assigned checkout. Serialize commands that write shared outputs; rebuild
in place when inputs, configuration or environment change. Do not create
per-agent or per-run copies of builds or output trees. Distinct paths required
by the build's configurations or frameworks are not duplicate checkouts.
Before using another output location or drive, explain the need, expected
storage, retention and alternatives and obtain requester approval. This rule
does not prohibit ordinary build tools from copying their required artifacts
into the assigned outputs.

When local commits are authorized, commit frequently at cohesive, working
increments after focused checks. Make each commit independently understandable
for human review and a useful recovery point; do not commit unrelated changes
or knowingly broken increments. Before handing off to the verifier, the
implementer performs the applicable build and focused checks for changed
behavior and material risks, including frontend build and lint where required,
subject to the [small-change exception](#gates-and-local-delivery),
resolves failures, and commits all in-scope changes when authorized. Report
the commit, commands and results in the [handoff packet](./HANDOFF.md).
If any required check fails, is skipped or cannot run, report the blocker
instead of presenting the work as ready. After a repair, rerun affected checks
and any other handoff checks whose results are invalidated; commit the scoped
repair when they pass. The verifier still owns final verification; a
checkpoint is not acceptance and does not authorize a push or destructive
rollback.

The verifier checks the commit named in the packet, in the same checkout and
branch. Independence comes from a separate, fresh verifier and paused agent
writers, not a separate worktree or copied sources. Pause agent writers while
it verifies, without asking the requester to stop editing. The verifier
confirms that the commit is `HEAD` and that `git status` shows no uncommitted
in-scope changes before and after verification; a changed or inaccessible
snapshot is not a pass. Serialize checks that share mutable resources and use
the same output paths. If an integrated snapshot differs from a verified lane
commit, the implementer reruns the affected handoff checks on the combined commit
before final verification.

When local commits are restricted, verify uncommitted state with the
[repository snapshot procedure](./PROCEDURES.md#uncommitted-snapshots) instead.

### Verification resources

Assign verification resources in every execution brief: checkout/worktree,
build-output paths, ports, database/storage fixtures, browser profile or
session, and cleanup owner as applicable. Separate worktrees do not isolate
ports, services or explicitly shared outputs. Serialize checks sharing these
resources and wait for completion and cleanup before transferring ownership.
Independent checks may run in parallel only when their resources are isolated.
Serialize them instead of creating copied checkouts, sources or output trees
for parallelism. Use owned fixtures and clean up only resources created for
the assignment.
For browser verification that starts a temporary server, keep its launch
handle, owner and port available through the last browser check. Then stop the
agent-owned server and verify that its process or listener has exited before
handoff. Keep it running only when the requester explicitly asks for continued
access; report that service and its owner. If ownership or termination cannot
be established, do not stop a possibly unrelated process; report the unresolved
resource instead.
Serializing separate build/test commands does not require serializing modules
within a test invocation. Use the runner's default module parallelism for final
QA; numeric overrides are explicit diagnostic settings. When full-tier checks
are required, use the
[final .NET QA command](../reference/DEVELOPMENT.md#final-net-qa) for the Release solution
build, full suite and retained evidence, and run the default frontend workspace
tests using the [frontend test command](../reference/DEVELOPMENT.md#frontend-tests).
The frontend tests may run alongside the .NET test phase after relevant builds
finish when their outputs, caches, ports and fixtures are isolated. Report each
suite's result and skips separately. Concurrent load affects timing measurements;
use a distinct benchmark profile for concurrent QA and do not use its timings
as performance baselines.
For direct specialist invocation, establish exclusive or isolated resources
before executing checks; report a blocker when ownership is uncertain.
For explicit network or download restrictions, apply the
[offline verification preflight](./PROCEDURES.md#offline-verification-preflight) before
implementation and the applicable expensive checks.

## Records and recovery

Agent context is not durable, so the state needed to verify or resume work
lives in Git and a few request files. Keep only these records, in
`.agent-work/<request-id>/`; small direct work needs none of them:

| Record | Needed when | Content |
| --- | --- | --- |
| Git commits | Always | What is done, as small, cohesive commits. |
| `request.md` | Coordinated or multi-session work | Original request, clarifications, scope, restrictions, deferrals, acceptance checklist and verification tier. Update it when the requester's direction changes. |
| `plan.md` | Several stories or parallel lanes | One line per story or lane: owner, state and latest packet. |
| Design proposal | An architecture gate applies | The proposal the verifier checks. |
| `handoffs/` | Every handoff, verdict and stop | [Packets](./HANDOFF.md); the newest is the current state. |

Do not keep status files, progress tables, completion estimates, model logs
or timelines; report progress in the conversation. Assign each record one
writer and do not overwrite earlier packets. Leave existing request folders,
including legacy `status.md` files, as they are; they are not maintained.

The [roadmap's current-status table](../ROADMAP.md#current-status) is the only
tracked status. After the verifier passes a delivery that changes a roadmap
slice's status, the implementer updates that slice's row in the same change.
It never marks a slice done on its own judgment; `Done` requires requester
confirmation.

On resume, read `request.md`, `git log` since the base and the latest packet.
Reconcile the actual checkout, permissions, running processes and resource
ownership. Reuse approvals whose reviewed revision is unchanged; do not treat
a rejection or a stopped or unknown worker as a pass. Do not start another
writer until the previous one has stopped or the new work is isolated.
Compare the latest requester direction with `request.md` using
[decision triage](./SPECIFICATION-PROCESS.md#decision-triage) before continuing.

### Work hierarchy and plans

For broad requests, use the [planning skill](../../.agents/skills/starlights-planning/SKILL.md)
to identify independently verifiable vertical stories, dependencies and
unallocated outcomes. Do not manufacture a hierarchy or IDs for a small change.
A story pass is not completion of the parent feature; keep outstanding
outcomes visible and verify the complete requested scope.
For parallel lanes, integrate a prerequisite before dependent work only after
any gate it requires has passed on the applicable commit. Keep unrelated
lanes isolated and serialize integration into the target checkout. Record a
prerequisite gate's verdict in its packet; do not create a gate per story.

### Progress and bounded escalation

Communicate meaningful progress and blockers. Batch actionable review findings;
retry a failed check only after a meaningful change or a diagnostic hypothesis.
Escalate unresolved product, evidence, permission or resource blockers rather
than repeatedly investigating unchanged conditions. Respect active processes
and resource ownership during recovery and repairs.

When an implementer stops at an execution limit, treat that as a handoff, not a
product blocker. Every stop is preceded by a [stop packet](./HANDOFF.md#stop).
Reconcile its changes, checks, ownership and any still-running processes,
then continue the same accepted outcome in the owned checkout: resume the
implementer when supported or start a new one from the packet. Preserve applicable
approvals, safety gates and independent review; do not restart intake. If
neither continuation is safe or available, report the specific constraint
and next recovery step rather than claiming delivery.

When verification rejections or expanding dependencies delay delivery,
recheck the requested outcome and identify the next user-visible increment.
Determine which prerequisites are essential; use a smaller in-scope path or
defer nonessential work under the prototype policy. Keep required safety and
independent verification gates; report a concrete blocker if no safe path
remains. If two consecutive continuations leave the same acceptance scenario
failing, choose a smaller increment or a specific new hypothesis rather than
resending the same assignment.

When handing off background work, distinguish running work, a required
decision, stopped work and verified delivery. State whether the runtime will
notify and resume the session when known; otherwise say that resumption is
unknown. Do not report a background assignment as completed delivery.

## Gates and local delivery

An ordinary ticket and acceptance checklist can proceed without a separate
specification approval. Apply independent upfront requirements review when
specified by [specification authoring process](./SPECIFICATION-PROCESS.md), and the
independent architecture gate when applicable under
[architecture standard](../standards/ARCHITECTURE.md). For implementer delivery,
the [verifier](../../.github/agents/starlights-verifier.agent.md) checks the
actual changes and acceptance criteria; an implementer cannot approve its own work.

Every implementation assignment must identify its approved outcome, bounded
capability/vertical slice, ownership boundaries and focused verification before
code is written. Implementers follow the applicable architecture, language,
frontend and testing standards, building behavior changes test-first under the
[testing standard](../standards/TESTING.md#meaningful-tests); they report a
discovered boundary or scope change and pause for the required approval
rather than deciding it during implementation. A shared-contract,
module-dependency or Ruleset-extension change follows the independent
architecture gate.

For Ruleset mechanics, follow the
[Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md) for material
claim verification and provenance. The verifier checks that evidence.

For integration-test design, implementation and QA, apply
[integration testing standard](../standards/INTEGRATION-TESTING.md). Include required
harness improvements in the prerequisites before assigning dependent journeys;
review shared-driver reuse and event/state verification at handoff.

For a complete request limited to documentation-only, non-executable comment
or whitespace changes, or small, demonstrably behavior-preserving syntax
changes, use the following exception to baseline and local final verification:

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
explicitly required check, independent review, applicable architecture gate
or the full-tier publication and release checks below. Report the checks
performed and any required checks not performed.

### Verification tiers

Before implementation, the implementer records the selected tier and its basis in
`request.md`, or in the conversation for direct work, and repeats it in the
handoff packet. The verifier checks the classification. Reassess it when scope
or risks change. Investigate uncertain
impact; if it remains uncertain, use full-tier verification. Ask the requester
when an essential decision or permission is unresolved, not to guess technical
facts.

- **Focused tier:** Use for bounded changes with none of the full-tier
  triggers below. Run affected project builds, focused tests for changed
  behavior and material risks, and applicable end-to-end acceptance journeys.
  Run frontend build and lint when affected. Merely using existing
  authentication, persistence, contracts or dependencies does not trigger
  the full tier. A compatible additive property, including a migration with a
  safe default or nullable value, can remain focused when supported data and
  existing guarantees remain intact. Adding content using existing supported
  mechanics can also remain focused.
- **Full tier:** Use when a change modifies authorization policies,
  permission or ownership enforcement or session handling; changes who can
  access sensitive data or how it is protected; risks supported data or changes
  its retention, concurrency, recovery or compatibility guarantees; changes
  shared contracts incompatibly or changes their existing semantics; changes
  runtime or build/test toolchain dependencies or build/test infrastructure,
  such as runner configuration,
  shared harnesses or CI; or changes Ruleset computation, selection semantics
  or Character invariants. A compatible additive shared-contract property alone
  does not trigger the full tier. Apply independent requirements and
  architecture gates separately, even for focused-tier changes. Before the
  first release, evaluate saved-data compatibility under the
  [prototype policy](../development/PROTOTYPING.md), not an assumed obligation
  to upgrade older pre-release saves.

For code work, run focused checks at baseline, during implementation and at
handoff, except as stated in the small-change exception. Select checks from
changed behavior, dependencies and material risks; report their basis and
reuse valid evidence for matching inputs and environments. Restoring ignored
scenarios alone does not require a rerun; report skips separately from passes.
Run full-tier suites at independent final acceptance, not intermediate story
or handoff gates. If an existing approved gate explicitly requires an earlier
full suite, reconcile that conflict with the requester before proceeding; do
not silently waive the gate or schedule an extra full run.

Before each handoff, the implementer completes the handoff checks above and
self-reviews the exact slice against its approved design and acceptance
criteria, mapping requirements to code and evidence in the packet. Include
unsupported, pending, invalid, stale and prohibited fallback paths where
relevant; these checks and self-review are not independent acceptance.

Run one final independent verification on the stable combined feature or
complete-request commit. For focused-tier code work, the verifier
verifies the focused checks and affected acceptance journeys independently.
For full-tier work, the verifier owns the Release .NET solution build and full
.NET suite, default frontend tests, applicable frontend build/lint and affected
acceptance journeys. A combined feature is full-tier if any included story is
full-tier. Explicitly requested checks and checks required by an approved gate
remain mandatory regardless of tier. For publication or release, run full-tier
checks regardless of the local tier or small-change exception. Focused
iteration checks may use Debug. Reuse matching build evidence where the
verification resource policy permits it.
Avoid separate verifier runs for every slice when they would only repeat
implementer checks. If an approved prerequisite gate requires independent story
verification before dependent work, run that gate's required focused checks
and save its verdict packet.
Reconcile conflicting full-suite requirements as described above. This
verdict is not final feature acceptance. Preserve existing explicit gates and
failed evidence; do not silently waive them. Use a bounded independent probe
when a concrete risk must be resolved before dependent work.

### Verification handoff and repairs

Before dispatching the verifier, commit all in-scope changes, write the
[handoff packet](./HANDOFF.md), pause writers and establish
[verification resource ownership](#verification-resources). Dispatch a fresh
verifier. Prefer a model from a different vendor than the implementer when
available. If the vendor or model is unknown or the same, report that
limitation with the delivery; it does not by itself block verification or
delivery. Retry a blocked verification only after an actual blocking condition
changes.
The verifier returns all findings in one verdict. The implementer repairs them
together, reruns affected and invalidated handoff checks and hands off again.
The verifier checks the repaired commit, reuses still-valid evidence and
repeats required final checks, including full suites when required and
invalidated. After two failed verification rounds, the implementer stops and
escalates the disputed findings to the requester. A failed, incomplete or
invalidated required final check cannot establish acceptance. Report failed,
skipped and unavailable required checks explicitly. Direct code work follows
the same repository verification requirements.

Local delivery reports the actual scope, snapshot, checks, verdict and
remaining blockers. Update the feature from its base when relevant, to avoid
conflicts, or when requested; an advanced base alone does not require an early
update. After verification passes, integrate into the base when authorized and safe.
If the combined result changes verified application inputs, repeat affected
checks and independent verification on that result before claiming delivery. A PR, push
or remote CI is not required for local delivery.
When publication is authorized, require independent full-tier verification on the exact
included snapshot before a push, PR or release merge.
Keep existing request records until the requester authorizes cleanup.

## Runtime checks

For branch cleanup, offline work, uncommitted snapshots and instrumentation
requests, follow the [situational procedures](./PROCEDURES.md).

Agent definitions and skill links are instructions, not proof of available
tools, isolation or permissions. Check the actual runtime when needed. Report
missing capabilities rather than claiming completion.
