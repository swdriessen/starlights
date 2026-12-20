# Development and verification reference

## Contents

- [Disposable verification environment](#disposable-verification-environment)
  - [Repeatable browser smoke workflow](#repeatable-browser-smoke-workflow)
- [Improvement scan](#improvement-scan)
- [Frontend dependencies](#frontend-dependencies)
- [Running tests](#running-tests)
  - [Using Visual Studio 2026](#using-visual-studio-2026)
  - [.NET CLI](#net-cli)
  - [Character-builder acceptance](#character-builder-acceptance)
  - [Final .NET QA](#final-net-qa)
  - [Test timing benchmarks](#test-timing-benchmarks)
  - [Frontend tests](#frontend-tests)

For prerequisites and normal application startup, see [Getting started](../../README.md#getting-started).

## Disposable verification environment

From the repository root, start a separate local environment for the Character
builder using the current checkout:

```powershell
aspire start --non-interactive --isolated --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj -- --verification
aspire wait app-character-builder --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj
aspire describe app-character-builder --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj
```

Use the builder URL reported by `aspire describe`. This mode starts a
session-scoped SQL Server and Azurite without the development data volumes,
applies migrations, and starts the backend and builder. It does not start the
other frontends or developer tunnel. Frontend workspace dependencies must
already be installed; verification mode does not install them at startup.
The isolated AppHost does not inherit the normal AppHost's user secrets.
To provision a demo account, set the secret parameter
**verification-demo-password** in the Aspire dashboard, then select **Create
demo account** on the running **backend** resource. The username is `demo`;
the password must meet the Identity password policy. Leave **Save to user
secrets** unchecked for a session-only value. Account creation is a separate
dashboard command; it does not happen automatically at startup. Changing the
parameter does not change an existing account's password.

Stop only this AppHost when finished:

```powershell
aspire stop --non-interactive --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj
```

Normal shutdown removes the session containers and their disposable data.
Do not use this mode for data you need to keep. Automatic recovery after an
abrupt termination and concurrent builds from the same checkout are not yet
supported; do not run verification and development builds in the same checkout
at the same time.

### Repeatable browser smoke workflow

The C# [Starlights CLI](../../tools/starlights-cli/Starlights.Cli) is designed for
agents and can also be run by developers. It is installed as a local .NET tool
per checkout or worktree. Install the frontend workspace dependencies, then
build and install the CLI and its matching Chromium browser from the repository
root in PowerShell:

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

Run the smoke workflow from anywhere inside the worktree:

```powershell
dotnet starlights verify smoke --human
```

`--human` opens a fresh, visible Chromium browser and adds a 500 ms delay between
Playwright actions. Use `--human --slow-mo 1000` for a longer delay, `--headed`
for a visible browser without delay, or omit both for headless execution.
`--slow-mo` accepts 0-5000 milliseconds and can also be used headlessly.
The delay is for observing actions, not for readiness detection. The browser
viewport is 1920×1080 in every mode.

The CLI uses Aspire's existing CLI to start this checkout with
`--isolated --verification`, wait for the builder, and discover its actual URL.
Playwright sets a generated session-only demo password in the dashboard,
runs **Create demo account**, then signs in, signs out, and signs in again
through the builder UI. It closes its browser and stops only its owned AppHost
on completion or a handled failure. It does not verify public registration,
create a Character, or seed an account automatically during startup.

Progress is written to stderr; stdout contains only the final JSON result
(or help or version text when requested). Agents should invoke the installed tool:

```powershell
dotnet starlights verify smoke
```

Use `dotnet starlights --help` (or `-h`) to list commands, and append
`--help` or `-h` to `verify`, `verify smoke`, or `scan` for command-specific
usage and options.

Exit codes are 0 for a passed journey and cleanup, 1 for failure, 2 for invalid
arguments, and 130 for interruption. A credential-free result is
also saved under `.agent-work/verification/<session-id>/result.json`.
No traces, screenshots or browser storage state are saved, because credential
entry must not leak into those artifacts. Add `--video` to opt in to 1080p WebM
recordings of the dashboard and builder journeys, saved as `01-dashboard.webm`
and `02-builder.webm` in the same folder and listed under `videos` in the
result. Passwords are typed into masked fields, but treat the videos as
session-local evidence and do not commit or share them.

The CLI refuses to reuse an AppHost already running in this checkout and
locks out another smoke invocation. Do not run other builds or manually start
Aspire in the same checkout during the workflow. Other worktree selection,
session retention and crash recovery are not supported yet. After a hard
termination, inspect the exact AppHost before stopping it and removing the
stale `.agent-work/verification-smoke.lock`; the CLI does not clear stale
locks or stop unidentified sessions automatically.

## Improvement scan

The same CLI collects deterministic improvement signals for the
[starlights-scout skill](../../.agents/skills/starlights-scout/SKILL.md). After
[installing the CLI](#repeatable-browser-smoke-workflow), run from the worktree
root:

```powershell
dotnet starlights scan
```

The scan performs a non-incremental Debug build of `Starlights.slnx` so every
compiler warning is reported, then runs the full .NET suite through the
[test timing benchmarks](#test-timing-benchmarks) script, which adds the run to
the benchmark history. This requires PowerShell 7.2 or newer (`pwsh`); the
scan checks for it before building. Stop other builds, tests and AppHosts in
the checkout first, because locked binaries fail the build. The scan then
checks relative Markdown links, heading anchors and link-path case, source
markers (TODO/FIXME/HACK comments, disabled tests, `[Obsolete]`, files of 400
or more lines), Git churn, production projects changed without test changes
in the last 14 days and projects without a matching test project, and Oxlint
diagnostics when `src/frontend/node_modules` exists. NuGet (`NU`) warnings
count as dependency hygiene.

| Option | Effect |
| --- | --- |
| `--no-tests` | Build only; omits test timing and skipped-test signals. |
| `--benchmark <run-directory>` | Reuse an existing `artifacts/test-benchmarks` run instead of building and testing. |
| `--since-days <1-365>` | Git history window (default 14). |
| `--dependencies` | Also query NuGet and npm for outdated and vulnerable packages; requires registry access. Local workspace packages are excluded. |
| `--output <directory>` | Report directory, relative to the current directory; inside the checkout it must be Git-ignored. |

Each run writes `scan.json` (all signals) and `scan.md` (top signals per kind
within each topic) to the Git-ignored `artifacts/scout/<id>/`. Stdout contains
only the final JSON result. The `status` is `completed` when the build passes
and the requested tests pass, `baseline-failed` when the build or tests fail,
`incomplete` when the requested tests produced no result, and `failed` when
the scan cannot run. Exit codes are 0 for `completed`, 1 for the other
statuses, 2 for invalid arguments and 130 for interruption. A failed detector
step is recorded in the report without failing the scan. Signals are evidence
for review, not verdicts: a large file or a project without a namesake test
project can be intentional.

## Frontend Dependencies

Install frontend dependencies from `src/frontend` using `npm ci`; the root lockfile covers all npm workspaces. Run `npm run build` there to build the shared packages and applications.

The frontend uses TypeScript 7 and Oxlint. Run `npm run lint` from `src/frontend` to lint every application and shared package, or use `npm run lint -w <workspace>` for one workspace. All workspaces use the shared `src/frontend/.oxlintrc.json` configuration.

Oxlint's native rules cover JavaScript/TypeScript checks, Rules of Hooks, Hook dependencies, and Fast Refresh exports. React Compiler-specific diagnostics from eslint-plugin-react-hooks are not included; this setup does not use ESLint or JavaScript lint plugins.

Browser API calls use relative `/api` paths, same-origin cookies and fresh antiforgery tokens for writes. Vite resolves its backend proxy from `VITE_API_BASE` or Aspire service discovery, preferring HTTPS when available; the standalone fallback is `http://localhost:5240`. If a standalone backend redirects HTTP to HTTPS, set `VITE_API_BASE` to its HTTPS URL instead. Production hosting must expose UI and API under one HTTPS origin. Only loopback development may use plain HTTP.

With the development API running, regenerate the typed client contracts from `src/frontend`:

```powershell
npm run generate -w @starlights/api-client -- http://localhost:5240/openapi/v1.json
```

Use the API's actual HTTP address when Aspire assigns a different port. Set `STARLIGHTS_OPENAPI_TYPESCRIPT` to the CLI script of a locally installed `openapi-typescript` 7.13.0 before running generation. The command produces TypeScript contracts from the published OpenAPI document; use the live API contract as the source for request and response shapes. [Identity.http](../../src/apps/Starlights.Application/Identity.http) demonstrates token, sign-in, session and sign-out requests.

## Running Tests

The .NET solution suite, frontend tests and opt-in acceptance checks are
separate. A passing default run does not establish that skipped SQL Server or
browser journeys were exercised. For agent-driven work, follow the
[verification gates](../agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery)
for test scope and timing.

### Using Visual Studio 2026

1. Open the **Test Explorer** window (**Test** > **Test Explorer**).
2. Click the **Run All Tests** button (or press **Ctrl+R, A**).

### .NET CLI

From the repository root, run the .NET test projects included in the solution:

```powershell
dotnet test --solution Starlights.slnx
```

The SDK configuration selects Microsoft.Testing.Platform. When selecting one
project, use `--project` rather than a positional project path. Fixtures requiring
explicit environment settings remain opt-in; inspect skipped results separately.

Shared integration hosts use local console logging instead of the
production Serilog OTLP exporter, avoiding collector connection and flush waits
during host disposal. Authentication, background workers and isolated databases
remain enabled.

Identity and private-file API tests run in `Starlights.Integration.Tests`
through the shared harness. `NewIntegrationTestBase.RestartIntegrationHostAsync()`
restarts the application while preserving the test's isolated storage, so restart
journeys do not need standalone application factories. Raw cookie-replay checks
can use `Host.CreateBrowserClient(handleCookies: false)` without automatic
antiforgery injection or redirects.
Private-file upload, list and delete journeys use `FileDriver`; its POST and
DELETE writes share the harness-owned browser token and cancellation helper.

### Character-builder acceptance

Run the API-backed [character-creation](../../src/tests/acceptance/Integration.Acceptance.Tests/Features/character-creation.feature)
and [class-progression scenarios](../../src/tests/acceptance/Integration.Acceptance.Tests/Features/character-class-progression.feature):

```powershell
dotnet test --project src\tests\acceptance\Integration.Acceptance.Tests\Integration.Acceptance.Tests.csproj
```

These scenarios use the shared harness with isolated storage and real cookie
authentication, not browser UI automation. The driver records the latest
successfully created Character ID in a scenario-owned
[CharactersDriverContext](../../src/tests/integration/drivers/Integration.Drivers.Characters/CharactersDriverContext.cs).
The same singleton is shared by the Character drivers in that scenario.
The [creation driver](../../src/tests/integration/drivers/Integration.Drivers.Characters/CharacterCreationDriver.cs)
owns Character creation, details and collection transport.
The [build driver](../../src/tests/integration/drivers/Integration.Drivers.Characters/CharacterBuildDriver.cs)
owns build-read and Choice-write transport, using the same context for convenience
reads and explicit Character IDs for multi-Character work.
The [class driver](../../src/tests/integration/drivers/Integration.Drivers.Characters/CharacterClassDriver.cs)
owns class-selection lookup and edits, including revision and notification handling.
Its no-ID overloads use the latest created Character; explicit-ID overloads support
multi-Character scenarios. Steps retain the scenario's expected class and saved-answer assertions.

### Final .NET QA

From the repository root, use PowerShell 7.2 or newer:

```powershell
pwsh -File .\tools\diagnostics\benchmark-tests.ps1 -Configuration Release -Profile final-qa
```

This builds the solution once, then runs the full .NET suite without rebuilding,
using the test runner's default module parallelism. It retains build/test logs,
TRX reports, counts and timings in a unique Git-ignored output directory.
When full-tier verification is required, final QA also requires the
[frontend tests](#frontend-tests); this command does not run them. SQL/browser
checks remain opt-in; report skips separately. See the
[diagnostics guide](../../tools/diagnostics/README.md) for output and comparison details.

### Test timing benchmarks

Use PowerShell 7.2 or newer to build once and benchmark the full .NET solution:

```powershell
pwsh -File .\tools\diagnostics\benchmark-tests.ps1
```

Reports and history remain in the Git-ignored `artifacts/test-benchmarks/`.
See the [diagnostics guide](../../tools/diagnostics/README.md) for focused runs,
comparison rules, retained output and the script's self-tests.

### Frontend tests

From `src/frontend`, run all workspace default test scripts:

```powershell
npm test --workspaces --if-present
```

The builder's Node.js suite is currently the only default workspace test script.
Confirm the expected suites executed and report failures and skips separately.
Under the [verification resource rules](../agentic-workflow/LOCAL-WORKFLOW.md#verification-resources),
these tests may run alongside the .NET test phase after relevant builds finish.
For concurrent QA, pass `-Profile final-qa-parallel-frontend` to the .NET QA
command to keep its measurements separate; do not use those timings as a
performance baseline. Use an uncontended run for timing comparisons.

The opt-in [browser contract tests](../../src/tests/integration/Starlights.Integration.Harness.Tests/BrowserContractTests.cs)
are not included in the default workspace tests. They reference frontend Node
scripts that are absent from this checkout, so the corresponding checks fail
until those scripts are restored or the tests are updated. With frontend
dependencies installed and Node.js 22.18+ on 22.x or 24+, the category can be
run from the repository root:

```powershell
$previous = $env:STARLIGHTS_RUN_BROWSER_CONTRACTS
try {
    $env:STARLIGHTS_RUN_BROWSER_CONTRACTS = '1'
    dotnet test --project src/tests/integration/Starlights.Integration.Harness.Tests/Starlights.Integration.Harness.Tests.csproj `
        --configuration Release --no-restore --filter "TestCategory=BrowserContracts"
} finally {
    $env:STARLIGHTS_RUN_BROWSER_CONTRACTS = $previous
}
```

Each live check owns a separate application host, account and isolated SQLite
storage. The runner passes random credentials only in its child Node process
environment. The category also exercises child-process failure and timeout
diagnostics. Missing Node, dependencies or scripts fail an opted-in run; without
the opt-in these contract tests are skipped. No manually provisioned server is
needed.

Harness callers can opt into real loopback HTTP without a separate application:

```csharp
await using var host = await IntegrationHost.CreateBuilder()
    .WithDriverAssemblies(typeof(MyTests).Assembly)
    .WithTestContext(testContext)
    .WithBrowserEnvironment()
    .BuildAsync(testContext.CancellationToken);
var origin = host.BrowserEnvironment!.BaseAddress;
```

Import `Starlights.Integration` and `Starlights.Integration.Extensions`.
Default `Build()` remains in-memory. Browser setup requires `BuildAsync()` and
owns one `http://127.0.0.1` listener with an OS-assigned port; callers cannot
combine external storage, test authentication or custom server/authentication
registrations. Test-only cookie settings permit this loopback HTTP transport;
production authentication and HTTPS settings are unchanged. Startup/readiness
and Node execution have bounded cooperative cancellation; arbitrary synchronous
caller configuration cannot be preempted. Dispose the host before touching its
environment storage. The published origin supports later external browser clients;
this increment does not launch a UI server or automate a Playwright journey.

Frontend build/lint and SQL Server, Azurite and UI/browser journeys remain
separate checks.
