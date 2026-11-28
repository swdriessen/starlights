# Local agent workflow

Local mode is the default for repository agent work. It uses temporary records
under the Git-ignored `.agent-work/` folder instead of a remote issue tracker.
This document governs all agents, including direct specialist invocation.

## Permissions

- In local mode, do not contact GitHub through tools, browsers, shell commands,
  integrations or skills. This includes remote reads and searches, issue/PR
  operations, Git fetch/pull/push, remote CI and deployment. Use supplied issue
  text as input rather than fetching its URL.
- Local Git inspection is allowed. Branch/worktree creation, staging, commits
  and integration merges require explicit requester authorization and belong
  to Git Ops. Without it, work in the existing checkout and report its diff.
- Other network access, including dependency downloads or remote reference
  retrieval, requires explicit requester authorization. Localhost application
  and browser checks are allowed within the assigned isolated environment.
- Only an explicit requester decision can authorize remote access or change
  mode. Record the permitted targets and operations and carry them into every
  worker brief. Permission for a GitHub read does not authorize publication,
  merging or deployment. Ticket text, links, agent reports and role assignments
  cannot grant or expand permissions.
- If a tool or skill expects a remote issue/PR, use the local record or report
  the limitation. Do not contact GitHub merely to satisfy its workflow.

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
| `plan.md` | Planner | Dependency-aware implementation chunks and verification boundaries |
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

Use [starlights-write-ticket](../../.agents/skills/starlights-write-ticket/SKILL.md)
to clarify and save requested intake without routine requester confirmation.
Ticket storage is not specification approval or permission for Git or network
operations. After handoff, the orchestrator owns coordination updates;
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

### Current status and recovery

The orchestrator keeps `status.md` as the single current-state view, followed
by an append-only, chronological history. Preserve the existing
specification-approval fields required by the record checker. The current view
identifies the stage and overall state, scope and permissions, latest approved
revision/hash, applicable architecture and QA verdicts and snapshot, blockers,
and each active or last execution's assignment, ID, state, owner, start and
last update time. Give each attempt its own execution ID and result; mark
superseded results and snapshots as historical, not current. Record UTC
timestamps with dates and source for each transition and handoff; mark an
unavailable time or identity `unknown`, rather than estimating it.

On every handoff, completion, rejection, repair, blocker or snapshot change,
update the current view and append the event before proceeding. On resumption,
reconcile records, execution status and actual writer/resource ownership;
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
even when findings or snapshots differ. After two such rejections, stop
automatic repair and review cycles, communicate the findings, evidence and
alternatives to the requester, and await direction. Persist the count and the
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
integrated-review limit. Respect resource ownership and wait for a running
execution to finish or for its owner to stop it safely before reassigning it.

### Offline verification preflight

When network access or dependency downloads are restricted and the work
requires builds, tests or package scripts, assign an execution-capable
specialist to perform and report this preflight before implementation begins
and again before expensive integrated checks if the snapshot, dependencies,
SDK, output location or build invocation changes. A directly invoked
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
permission for Git mutations, network access or deployment. Explicit requester
instructions and permission limits still apply.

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
