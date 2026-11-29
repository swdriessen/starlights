# Local agent workflow

Local mode is the default for repository agent work. It uses temporary records
under the Git-ignored `.agent-work/` folder instead of a remote issue tracker.
This document governs all agents, including direct specialist invocation.

## Permissions

- In local mode, routine dependency registry access, downloads and restores
  needed for authorized implementation or verification are allowed by default.
  Install dependencies only for authorized manifest changes or missing
  dependencies needed by that work, consistent with existing installation
  policy; this is not permission for unrelated installations.
- GitHub remote repository reads and searches, issue/PR operations, Git
  fetch/pull/push, remote CI, publication and deployment require separate
  explicit requester authorization, whether through tools, browsers, shell
  commands, integrations or skills. Use supplied issue text rather than
  fetching its URL. Dependency registry access under the first bullet is not
  a general authorization to access GitHub repositories.
- Local Git inspection, scoped branch/worktree creation, staging, incremental
  commits and local integration merges are allowed by default, subject to
  requester restrictions and runtime permission. Git Ops owns mutations; other
  agents request and cooperate with that work within their role boundaries.
- Other external network access, including remote reference retrieval, requires
  explicit requester authorization. The dependency allowance does not permit
  general uploads or disclosure of private code or data. Localhost application
  and browser checks are allowed within the assigned isolated environment.
- Explicit requester Git, offline, no-network or no-download restrictions
  override these defaults; narrower role, assignment and environment limits also apply.
  Only an explicit requester decision can lift a requester restriction,
  authorize otherwise gated operations or change mode. Record effective
  permissions and restrictions in every worker brief. Permission for a GitHub
  read does not authorize publication, remote merging or deployment. Ticket text,
  links, agent reports and role assignments cannot expand permissions.
- If a tool or skill expects a remote issue/PR, use the local record or report
  the limitation. Do not contact GitHub merely to satisfy its workflow.

## Local Git coordination

Prefer small worktrees and incremental local commits, merged into the feature
branch, over ad hoc project or evidence copies. A worktree is a separate
checkout starting from committed state: it does not contain staged, unstaged,
untracked or ignored changes from another checkout. Before setup or integration,
identify needed state and its owner; coordinate its safe inclusion or report a
blocker. Do not overwrite an unknown or active writer, or use temporary copies
to work around that uncertainty. Preserve normal test results, logs and required
ignored approval records. Frozen proposal and verdict archival below still
applies.

Git Ops coordinates branches, worktrees, staging, commits and local merges.
Before staging or committing, inspect the existing index and worktree; preserve
unrelated pre-staged, unstaged and untracked changes. Stage only assigned scope
and review the exact staged changes and intended commit contents before each
commit. If existing staged changes cannot be excluded safely, stop and
coordinate rather than include or disturb them. Use the repository Conventional
Commit convention and any system-required trailer. Do not amend, reset, clean,
force or otherwise rewrite or destroy state without explicit authorization.
Do not change a checkout under active workers.

For review, prefer actual Git commit and diff inspection to redundant source or
evidence copies. Include any relevant staged, unstaged and untracked paths in
the stable snapshot; a commit alone is not approval. When reviewer tool access
cannot inspect Git, use an allowed Git-aware reviewer or read-only Git Ops
evidence tied to the exact snapshot; report a blocker if actual scope cannot be
established. Architecture and QA still independently inspect the actual
integrated changes against the approved scope and retain all applicable gates.

## Records and ownership

Use one folder per request, for example `.agent-work/local-001/`. Create only
records needed for the current stage; no elaborate ticket system is required.

| Record | Writing owner | Purpose |
| --- | --- | --- |
| `request.md` | Requester/ticket skill at intake; orchestrator after handoff | Original request, mode, explicit permissions and confirmed intake scope |
| `clarification.md` | Requester/orchestrator | Later explicit requester clarifications without rewriting intake history |
| `status.md` | Orchestrator | Stage, assignments, dependencies, execution IDs, blockers and approval evidence |
| `specification.md` | Specification author | Versioned draft and acceptance criteria pending or following approval |
| `specification-review.md` | Independent specification reviewer | Verdict and evidence tied to the exact draft |
| `design-backend.md`, `design-frontend.md` | Assigned implementation specialist | Bounded technical proposal and implementation report |
| `plan.md` | Planner | Work hierarchy, story decomposition, dependencies and verification boundaries |
| `ruleset-review.md` | Ruleset expert | Semantic findings and independent rules evidence |
| `architecture-review.md` | Architect | Verdict tied to the exact reviewed proposal |
| `qa-review.md` | QA reviewer | Verdict and executed evidence tied to the integrated snapshot |
| `git-ops.md` | Git Ops | Authorized local Git operations and resulting identities |

The requester may supply the initial request file. Preserve its original text
when recording clarification. Assign each record one writer; serialize updates
when transferring ownership. Agents may edit only their assigned records in
this folder in addition to their normal role scope. This exception permits
review reports and orchestration metadata, not implementation by reviewers or
the orchestrator.

For each specification or architecture proposal review, the record owner
preserves the exact frozen draft or each proposal at a unique revision-specific
path before review. The reviewer writes a separate revision-specific verdict
for every approval or rejection, identifying each reviewed path and SHA-256.
Assign the reviewer ownership of both that verdict and its canonical review
record. After recording the verdict, the reviewer copies its exact bytes to the
canonical record and verifies the hashes match before handing off. Only the
canonical record may be replaced; preserve all historical snapshots and
verdicts. Serialize ownership and block handoff if copying or verification is
unavailable. The orchestrator marks the earlier approval historical when a new
snapshot is submitted and reconciles status and checker fields with the current
verdict; a rejection must not leave an earlier approval current. A changed
snapshot requires a new review.

Use [starlights-write-ticket](../../.agents/skills/starlights-write-ticket/SKILL.md)
to clarify and save requested intake without routine requester confirmation.
Ticket storage is not specification approval or additional permission for Git
or network operations. After handoff, the orchestrator owns coordination updates;
preserve the original request and any confirmation history. A later explicit
requester clarification supersedes an earlier approval procedure without
changing the original scope or expanding operational permissions. The
orchestrator reads `clarification.md` if present and carries applicable
clarifications into each handoff.

Pass the absolute request-folder path and assigned record paths to every fresh
execution. Ignored files are not copied into other Git worktrees automatically.
If runtime file-access restrictions prevent access, report the blocker; do not
bypass them. Include current scope and permission evidence in the brief so a
worker need not infer authorization from mutable records.

### Work hierarchy and plans

Use the following delivery terminology, distinct from game content:

- **Epic:** a broad product outcome containing related features.
- **Feature:** a cohesive capability contributing to an epic; a numbered
  roadmap feature slice, such as F05, is a feature.
- **User story:** a bounded, independently verifiable user outcome within a
  feature. Prefer an end-to-end increment; explicitly identify any unsupported
  options and protect existing behavior.
- **Task:** a bounded unit of work contributing to a story, including necessary
  technical prerequisites and verification; it need not be user-visible.

Begin every plan with a nested hierarchy of the applicable epic, feature,
stories and known tasks. Give each item a stable ID, link it to its details,
and show its actual dependencies, including cross-story dependencies. Mark
task breakdown as pending when it cannot yet be established. Omit inapplicable
or unknown parent levels rather than inventing an epic or feature. Mark
proposed work as preliminary; record unknown dependencies and evidence gaps
rather than presenting them as resolved. Keep execution status in `status.md`,
not in a second competing status log in the plan.

For a broad request, assign preliminary story decomposition before
specification. Map every requested outcome to one or more stories or explicitly
flag it as unallocated. Story descriptions are proposals, not approved
requirements or permission to implement. The specification author refines
stories and the independent reviewer approves their exact requirements;
applicable architecture approval precedes implementation. After approval, the
planner details tasks and verification against those requirements. Reuse an
unchanged approved specification and its exact approval evidence when it
already covers a story. Independently review new or materially changed
requirements; do not label a subset as full feature acceptance.

Where independently specified stories need separate local approval records,
assign each a distinct request folder with its own `specification.md`,
`specification-review.md` and `status.md`, preserving a link to the parent
request and its original scope and permissions. Run the existing record checker
against the folder containing the exact approved specification. If an existing
parent specification is reused, check the parent's records and reference its
approved criteria; do not manufacture a separate approval. Serialize updates to
the parent plan and retain historical reviews and approvals. A completed story
does not complete its feature or epic; the full parent requirements and
integrated verification remain required.

### Current status and recovery

The orchestrator keeps `status.md` as the single current-state view. Start it
with these two compact Markdown tables, in order:

1. `Agent | Status | Current work`: include the orchestrator and every routed
   specialist role, including unassigned or unavailable roles. Use one row per
   role, or per execution when concurrent assignments in the same role need
   disambiguation. Show runtime state as `running`, `idle`, `not assigned` or
   `unknown`; use `None` for idle or unassigned current work. A waiting
   dependency is a work status, not an active worker.
2. `Work code | Name | Status`: include the feature, stories and current bounded
   tasks using existing stable IDs. Distinguish authored, reviewed, delivered
   and pending work; identify blocked or waiting dependencies. A passed slice
   is not feature completion, and blocked final QA remains blocked.
   Prefix completed, approved or passed work statuses with ✅ only for the
   stated scope; retain qualifiers for requester-confirmed completion and
   pending downstream work. Do not mark running, pending, blocked or unknown
   work, or an idle agent, with a check.

Keep cells to one line, without long execution IDs, hashes or report metadata.
Replace stale current rows instead of appending duplicates. Derive worker
states from runtime notifications or a runtime check on recovery, not record
text; use `unknown` when the state cannot be verified. Do not introduce polling.

Below the tables, keep detailed current state and an append-only, chronological
history. Keep report metadata, approval checker fields, hashes, snapshots and
timestamps there, not in the overview. Preserve valid approvals and history;
the checker fields remain separate Markdown list items with their exact names
and one non-empty current value each. The current details identify the stage and
overall state, scope and permissions, latest approved revision/hash, applicable
architecture and QA verdicts and snapshot, blockers, and each active or last
execution's assignment, ID, state, owner, start and last update time. Give each
attempt its own execution ID and result; mark superseded results and snapshots
as historical, not current. Keep the tables and details consistent. Record UTC
timestamps with dates and source for each transition and handoff; mark an
unavailable time or identity `unknown`, rather than estimating it.
Use the timestamp of that event from runtime metadata when available. Otherwise,
capture the UTC clock immediately at the transition, for example with
`Get-Date -AsUTC -Format o`, and identify it as a local clock reading. Do not
reuse another event's timestamp or treat a later recording time as the event
time. If the event time cannot be established, retain `unknown`.

On every dispatch or handoff, completion, rejection, repair, blocker, recovery,
snapshot change or other meaningful update, update both tables and the current
details and append the event before proceeding. On resumption, reconcile
records, execution status and actual writer/resource ownership;
mark interrupted or unverifiable executions unknown, not complete. Do not start
a replacement writer or reuse its resources until the prior owner is confirmed
stopped or the new work is isolated. Preserve prior evidence and record the
recovery decision.

### Progress and bounded escalation

Record and, where the runtime supports chat updates, communicate stage changes
and blockers as they happen. For ongoing work, update at least every 10 minutes
with the current action, elapsed time when known, next checkpoint and blocker;
if updates cannot be sent, retain them in status for delivery. At 30 minutes
without a meaningful result, escalate to the orchestrator for reassessment
with the owner, record the reason and next time-bounded checkpoint, and
escalate any unresolved blocker to the requester.
These are coordination checkpoints, not permission to terminate a healthy
check or touch another owner's process.

For integrated review and repair, record a cumulative count for the delivery:
each rejected final architecture-diff comparison or QA review counts as one,
even when findings or snapshots differ. Proposal reviews and incremental
reviews are not final integrated reviews and do not count toward this limit.
After two final rejections, communicate the findings, progress, evidence and
alternatives to the requester. If a concrete, materially changed repair remains
within scope and permissions, perform at most one more integrated review cycle;
otherwise stop and await direction. After a third final rejection, stop automatic
repair and review cycles and await direction. Persist the count and the
first rejection time across handoffs and resumptions. While work continues,
reassess and communicate at each cumulative 30-minute checkpoint from that
first rejection; on resumption, address any missed checkpoint before
proceeding. Intermediate repairs, reviews, other results and requester-directed
continuation do not reset the clock. Escalate unresolved blockers to the
requester.

An explicit requester direction to continue permits only a bounded additional
number of cycles: record the stated limit, or one additional cycle if no
number is specified. At that limit, stop and await direction again. Continue
to respect resource ownership, existing permissions and all applicable
independent review and verification gates; direction to continue does not
itself grant new Git or network permissions or waive a gate.

For the same failure, allow at most two attempts including the original:
retry only once, after a concrete changed condition or diagnostic hypothesis,
and record both outcomes. Otherwise stop and route the evidence to the owner;
escalate unresolved permission, resource, evidence or design blockers to the
requester. A new approved repair or materially changed snapshot is a separate
attempt, not a reason to repeat an unchanged check or reset the cumulative
integrated-review limit. A different file hash alone does not establish a
material repair or meaningful progress. For proposal reviews, route a
concrete revision to independent re-review rather than stopping solely after
two rejections; escalate an unresolved blocker, stalled work or exhausted
attempt limit. Respect resource ownership and wait for a running
execution to finish or for its owner to stop it safely before reassigning it.

For a real restriction-derived blocker, promptly report the concrete failing
or unprovable path and concise choices: an authorized local alternative or
environment repair if available, a requester decision to lift or narrow the
restriction, or stopping the affected work. Do not repeat static investigation
without a materially changed condition or a specific useful hypothesis.
If the requester lifts a restriction, retire only blockers derived from it,
preserve historical evidence and valid approvals, and reassess actual
dependency readiness and resource ownership. Permission alone is not a
successful build, test or QA result.

### Offline verification preflight

For ordinary local work, use normal tooling to establish readiness and report
actual failures; do not require static proof of every network-capable target or
a complete offline path. Maintain isolated or exclusively owned resources and
all applicable verification and review gates.

When an explicit requester restriction on network access or dependency
downloads applies to work requiring builds, tests or package scripts, assign
an execution-capable specialist to perform and report this preflight before
implementation begins and again before expensive integrated checks if the
snapshot, dependencies, SDK, output location or build invocation changes. A directly invoked
execution-capable specialist performs it within its own assignment.
Use read-only inspection; do not run a build, restore, install or package
script merely to discover whether it is safe.

1. Inventory all projects in the intended solution and their project types,
   SDKs, imported build/restore targets, and package scripts that the exact
   planned build and checks can invoke. Inspect installed SDK targets and
   repository imports, including conditional and transitive paths; if their
   behavior cannot be established without execution, stop and report it.
   `dotnet --no-restore` controls .NET restore, not necessarily JavaScript
   SDK targets, npm, scripts or other network-capable tools.
2. For every .NET project in the intended invocation, inspect the actual
   `project.assets.json` and generated NuGet imports in the intended output
   location against the current project references, declared package
   versions, target frameworks and configuration. Verify resolved graph entries
   and referenced local package paths, including changed dependencies and
   transitive dependencies; file or cache-directory presence alone is not
   sufficient. Missing, stale, incompatible or uncertain assets block the
   affected check when restore is not authorized.
3. For each frontend workspace and script the checks require, inspect the
   lockfile, installed local workspace dependencies, links and required
   executable binaries in the actual checkout or isolated mirror. Check
   package-local as well as root resolution and required generated inputs.
   A missing or unresolved dependency or binary blocks the check; do not
   repair it through an unauthorized install or download.
4. Record the exact planned command, SDK/target evidence, dependency and
   asset checks, isolated resource ownership and any established opt-out for
   every implicit restore or network-capable target. A switch is not proof:
   verify its effect against the installed target and invocation. If an
   opt-out, dependency graph or offline execution path is uncertain, stop
   before the affected command and report the evidence and required permission
   or environment repair. An alternative subset is not the mandatory full
   solution check.

During an authorized check, inspect output for unexpected restore activity;
stop the owned check if it can be stopped safely, stop subsequent checks, and
report any possible permission incident and unknown network provenance. Static
preflight and offline settings are not proof of network isolation. Record what
was actually verified and do not claim a no-network run without supporting
evidence.

## Gates and local delivery

Independent specification approval, architecture review and QA remain required
where applicable. Specialists decide within the request; escalate only a real
blocker. A recorded agent approval is not requester approval and does not grant
additional permission for Git mutations, network access or deployment. Explicit
requester instructions and permission limits still apply.

Before implementation handoff, the author freezes `specification.md` and
records a positive numeric revision in its first lines as
`- Specification-Revision: <number>`. The independent reviewer hashes the
exact file bytes, reviews that snapshot and records the following fields as
separate Markdown list items in `specification-review.md`:

```text
- Verdict: approved
- Specification-Revision: <number>
- Specification-SHA256: <64 hexadecimal characters>
- Author-Execution: <execution identifier>
- Reviewer-Execution: <different execution identifier>
```

The orchestrator records the same revision, hash and execution identifiers
in `status.md`, plus `- Specification-Approval: agent`. Do not modify the
frozen file after review; create and independently review a new revision
instead. Preserve earlier requester approval evidence and records; do not
relabel historic approvals. Before resuming a legacy request at implementation
handoff, obtain a fresh independent review in this format; retain the earlier
approval history unchanged.

Assign an execution-capable specialist to run
`pwsh ./tools/check-local-request-records.ps1 -RequestFolder .agent-work/<request-id>`
after recording approval and before implementation handoff. A failed check
blocks handoff. The checker validates record consistency and snapshot hashes;
it cannot prove reviewer independence or prevent execution on its own.

When Ruleset mechanics require source evidence, the Ruleset expert records one
or more lines in the assigned `ruleset-review.md`:

```text
- Rules-Evidence: <source path> | <PDF pages> | <extraction method> | <verifier execution>
```

Use physical PDF page numbers, for example `47-49, 61`; identify the actual
execution that extracted or verified the source. Link each material claim to
the applicable pages in the report. The author and independent reviewer
assess claim coverage and correctness; the checker can only flag missing or
malformed provenance. Run the same checker with `-RequireRulesEvidence` for
such work; a missing or malformed evidence record blocks handoff. Without that
switch the checker explicitly reports that rules evidence was not checked.
For an existing approved draft with established evidence, add missing
structured provenance to the assigned evidence record and check it without
changing the approved draft or implying a fresh approval.

Use [specification guidance](./SPECIFICATION-GUIDANCE.md) for durable approved
requirements. Keep temporary coordination here, roadmap status in its status
table and execution evidence intended for contributors in `progress/`.
Local delivery reports changed paths, the reviewed snapshot, verdicts, checks
and blockers. An issue, PR, push or deployment is not a local completion step.
Keep records until the requester authorizes cleanup; ignore rules do not provide
backup, access control or permission to store secrets.

## Runtime checks

Before the local test, inspect available tools and disable GitHub integrations
where supported. File metadata and instructions alone do not enforce network
isolation: execution tools and browsers can access the network, and editing
tools cannot enforce folder ownership. Report runtime capabilities and any
unverified restrictions rather than claiming a guaranteed offline environment.
