# Starlights CLI

The Starlights CLI provides development verification and repository improvement
scans for agents and contributors. It is installed as a local .NET tool for each
checkout or worktree.

## Contents

- [Install](#install)
- [Help and output](#help-and-output)
- [Browser smoke workflows](#browser-smoke-workflows)
- [Improvement scan](#improvement-scan)
- [Repository snapshots](#repository-snapshots)

## Install

For general development prerequisites, see [Getting started](../../README.md#getting-started).
Install the frontend workspace dependencies, then build and install the CLI and
its matching Chromium browser from the repository root in PowerShell:

```powershell
Push-Location src\frontend
npm ci
Pop-Location
.\tools\starlights-cli\install.ps1
```

The script packs the CLI from this worktree with a unique prerelease version
and records it in the Git-ignored root `dotnet-tools.json`. Local tool binaries
are shared through the NuGet cache, so the unique version keeps each worktree
on its own build. Rerun the script after changing the CLI; use
`-SkipBrowserInstall` when Chromium is already current.

## Help and output

Run the installed CLI from anywhere inside the worktree. Use `--help` or `-h`
to list commands or see command-specific options:

```powershell
dotnet starlights --help
dotnet starlights verify --help
dotnet starlights verify smoke --help
dotnet starlights verify smoke2 --help
dotnet starlights scan --help
dotnet starlights snapshot --help
```

Progress and errors go to stderr; command results are JSON on stdout, except
for help and version text. Exit codes are 0 for success, 1 for failure, 2 for
invalid arguments and 130 for interruption.

## Browser smoke workflows

Run the smoke workflow with a visible browser:

```powershell
dotnet starlights verify smoke --headed --slow-mo 500
dotnet starlights verify smoke2 --headed --resolution 1080
```

`--headed` opens a fresh, visible Chromium browser; omit it for headless
execution. `--slow-mo` accepts 0-5000 milliseconds and can also be used
headlessly. The delay is for observing actions, not for readiness detection.
`--resolution` sets the browser viewport and video size to `720` (1280×720,
the default) or `1080` (1920×1080).

The CLI uses Aspire's existing CLI to start this checkout with
`--isolated --verification`, wait for the builder, and discover its actual URL.
Playwright sets a generated session-only demo password in the dashboard,
runs **Create demo account**, then signs in, signs out, and signs in again
through the builder UI. The `smoke` command stops after this sign-in journey.
The separate `smoke2` command continues by creating a level 3 Human Fighter
with the Soldier background and Champion subclass, then verifies that its
saved build reopens with a ready sheet. Both commands accept the same browser
options: `--headed`, `--slow-mo`, `--resolution` and `--no-video`.

The CLI closes its browser and stops only its owned AppHost on completion or a
handled failure. It does not verify public registration or seed an account
automatically during startup.

Agents can run the installed tool without browser display:

```powershell
dotnet starlights verify smoke
```

Exit code 0 requires a passed journey and cleanup. A credential-free result is
also saved under `.agent-work/verification/<UTC-timestamp>-<session-id>/result.json`.
The timestamp uses `yyyyMMddTHHmmssZ`; the session ID remains a full GUID.
No traces, screenshots or browser storage state are saved, because credential
entry must not leak into those artifacts. By default, VP9 WebM recordings are
saved as `01-dashboard.webm`
and `02-builder.webm` in the same folder and listed under `videos` in the
result. For `smoke2`, the builder recording also includes Character creation
and reopening. Use `--no-video` to disable recordings. Passwords are typed into
masked fields, but treat the videos as potentially sensitive session-local
evidence and do not commit or share them.

The CLI refuses to reuse an AppHost already running in this checkout and
locks out another smoke invocation. Do not run other builds or manually start
Aspire in the same checkout during the workflow. Other worktree selection,
session retention and crash recovery are not supported yet. After a hard
termination, inspect the exact AppHost before stopping it and removing the
stale `.agent-work/verification-smoke.lock`; the CLI does not clear stale
locks or stop unidentified sessions automatically.

## Improvement scan

The CLI collects deterministic improvement signals for the
[starlights-scout skill](../../.agents/skills/starlights-scout/SKILL.md). After
[installing the CLI](#install), run:

```powershell
dotnet starlights scan
```

The scan performs a non-incremental Debug build of `Starlights.slnx` so every
compiler warning is reported, then runs the full .NET suite through the
[test timing benchmarks](../../docs/reference/DEVELOPMENT.md#test-timing-benchmarks)
script, which adds the run to the benchmark history. This requires PowerShell
7.2 or newer (`pwsh`); the scan checks for it before building. Stop other
builds, tests and AppHosts in the checkout first, because locked binaries fail
the build. The scan then checks relative Markdown links, heading anchors and
link-path case, source markers (TODO/FIXME/HACK comments, disabled tests,
`[Obsolete]`, files of 400 or more lines), Git churn, production projects
changed without test changes in the last 14 days and projects without a matching
test project, and Oxlint diagnostics when `src/frontend/node_modules` exists.
NuGet (`NU`) warnings count as dependency hygiene.

| Option | Effect |
| --- | --- |
| `--no-tests` | Build only; omits test timing and skipped-test signals. |
| `--benchmark <run-directory>` | Reuse an existing `artifacts/test-benchmarks` run instead of building and testing. |
| `--since-days <1-365>` | Git history window (default 14). |
| `--dependencies` | Also query NuGet for outdated and vulnerable packages and npm for outdated packages; requires registry access. Local workspace packages are excluded. |
| `--output <directory>` | Report directory, relative to the current directory; inside the checkout it must be Git-ignored. |
| `--topic <topic>` | Collect one topic rather than all topics; use `dotnet starlights scan --help` for the supported names. |

For example:

```powershell
dotnet starlights scan --topic documentation --no-tests
```

The selected baseline still runs for a scoped scan; unrelated detectors are
skipped, and the reports and counts contain only the selected topic. Combine
`--topic dependency-hygiene` with `--dependencies` to include registry queries.

Each run writes `scan.json` (collected signals) and `scan.md` (top signals per
kind within each selected topic) to the Git-ignored `artifacts/scout/<id>/`.
The `status` is `completed` when the build passes and the requested tests pass,
`baseline-failed` when the build or tests fail, `incomplete` when the requested
tests produced no result, and `failed` when the scan cannot run. Exit codes
are 0 for `completed`, 1 for the other statuses, 2 for invalid arguments and
130 for interruption. A failed detector step is recorded in the report without
failing the scan. Signals are evidence for review, not verdicts: a large file
or a project without a namesake test project can be intentional.

## Repository snapshots

The snapshot is a fingerprint and manifest of repository state, not a copy of
the checkout or its environment. From the repository root, pause writers and use
distinct Git-ignored paths for each capture:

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
both sides with the same tool. The fingerprint covers `HEAD`, the index, status
and non-ignored working files; it excludes ignored files, installed dependencies
and the environment. Capture reads twice to detect changes between passes, but
does not freeze writers or guarantee detection of changes reverted between
observations. It rejects unsupported file types and symlink parents.

Ordinary Unicode paths are supported. The CLI fails explicitly for Git paths
that are not UTF-8. For raw non-UTF-8 Unix filenames, use the retained
`node tools/repository-snapshot.mjs capture [repository]` and
`node tools/repository-snapshot.mjs compare <before.json> <after.json>` for
both captures and comparison instead. The fallback requires Node.
