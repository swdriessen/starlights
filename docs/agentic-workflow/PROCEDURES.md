# Situational workflow procedures

## Contents

- [Branch scope](#branch-scope)
- [Uncommitted snapshots](#uncommitted-snapshots)
- [Offline verification preflight](#offline-verification-preflight)
- [Instrumentation requests](#instrumentation-requests)

These procedures extend [local workflow](./LOCAL-WORKFLOW.md) for situations
that most requests do not meet. Read a section only when its situation applies.

## Branch scope

For consolidation or cleanup, identify the branches belonging to the current
request from their purpose, ownership and history before authorizing any
merge, ref deletion or worktree removal. A broad request to consolidate or
clean up branches applies to the current work, not unrelated branches.
Require explicit requester authorization identifying those unrelated branches
before including them; age alone does not establish
ownership or permission. Keep unassigned branches and their history intact.
This applies equally to history-only merges, which still add ancestry.

Perform only the identified branch operations, or delegate them to a lane
implementer; the implementer remains responsible for confirming their scope. Treat
deleting a branch reference and deleting build artifacts as separate
operations: removing a reference does not itself reclaim worktree disk space.

## Uncommitted snapshots

When local commits are restricted, verify uncommitted state with the
versioned Starlights CLI snapshot command. Install the CLI using the
[local CLI setup](../reference/DEVELOPMENT.md#net-cli) first.
Implementer and verifier run it from the repository root with writers paused.
The snapshot is a fingerprint and manifest of repository state, not a copy of
the checkout or its environment. In PowerShell, use distinct, Git-ignored paths
for each capture:

```powershell
dotnet starlights snapshot capture . | Set-Content -Encoding utf8 .agent-work\before.json
if ($LASTEXITCODE -ne 0) { throw 'Snapshot capture failed' }
dotnet starlights snapshot capture . | Set-Content -Encoding utf8 .agent-work\review.json
if ($LASTEXITCODE -ne 0) { throw 'Snapshot capture failed' }
dotnet starlights snapshot compare .agent-work\before.json .agent-work\review.json
```

Capture writes JSON to stdout and errors to stderr; it exits 0 on success or 2
on error. Compare writes a JSON result with changed paths and fields to stdout;
it exits 0 for a match, 1 for changes and 2 for an error or incompatible
algorithm. It reports errors on stderr. Capture defaults to the current
repository when its optional path is omitted. Git is required; on Unix the
command also uses `/bin/sh`, `readlink` and `stat`.

The CLI format `starlights-cli-repository-snapshot-sha256-v1` is distinct from
the Node script's format. Do not compare one format with the other; recapture
both sides with the same tool. If the snapshot changed, stop, identify the
owner and impact, rerun invalidated checks and retry on a stable snapshot.
The fingerprint covers `HEAD`, the index, status and non-ignored working
files; it excludes ignored files, installed dependencies and the environment.
Capture reads twice to detect changes between passes, but does not freeze
writers or guarantee detection of changes reverted between observations.
It rejects unsupported file types and symlink parents.

Ordinary Unicode paths are supported. The CLI fails explicitly for Git paths
that are not UTF-8. For raw non-UTF-8 Unix filenames, use the retained
`node tools/repository-snapshot.mjs capture [repository]` and
`node tools/repository-snapshot.mjs compare <before.json> <after.json>` for
both captures and comparison instead. The fallback requires Node.

## Offline verification preflight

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
3. Report commands, dependency evidence, resource ownership and verified
   opt-outs for every network-capable path in the handoff packet. If behavior
   or dependencies are uncertain, stop before the affected command and report
   the blocker.
4. Repeat the preflight when relevant checkout, dependencies, SDK, outputs
   or commands change. During checks, stop safely and report unexpected restore
   activity; do not claim network isolation without evidence.

## Instrumentation requests

For an instrumentation request, apply the
[observability standard](../standards/ARCHITECTURE.md#observability): identify the
flow's entry point, completion boundary and diagnostic question, then verify its
end-to-end telemetry. Treat Aspire visibility during development and
release-capable instrumentation as the default intent. Report test-fixture
timings separately from application timings and preserve applicable permission
limits when configuring exporters or running environments.
