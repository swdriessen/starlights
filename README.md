# Project Starlights

This is a work-in-progress project intended as an online toolset to enhance tabletop role‑playing games. Its initial focus is creating characters for Dungeons & Dragons in the form of an online version of [Aurora](https://www.aurorabuilder.com), which was my original creation years ago.

If you'd like to see this project grow, please consider giving it a star :star: — thank you!

There is no public-facing website hosted for this project at this time, and more details will be shared as development progresses.

Start with the [documentation index](docs/README.md) for product contracts,
current delivery status and implementation references.

## Contents

- [Running Locally](#running-locally)
  - [Prerequisites](#prerequisites)
  - [Using Visual Studio](#using-visual-studio)
  - [Using Aspire CLI](#using-aspire-cli)
  - [Disposable verification environment](#disposable-verification-environment)
    - [Repeatable browser smoke workflow](#repeatable-browser-smoke-workflow)
  - [Initial Setup](#initial-setup)
  - [Frontend Dependencies](#frontend-dependencies)
  - [Private File Library](#private-file-library)
- [Running Tests](#running-tests)
  - [Using Visual Studio 2026](#using-visual-studio-2026)
  - [.NET CLI](#net-cli)
  - [Character-creation acceptance](#character-creation-acceptance)
  - [Final .NET QA](#final-net-qa)
  - [Test timing benchmarks](#test-timing-benchmarks)
  - [Frontend tests](#frontend-tests)
- [Architecture](#architecture)
- [Acknowledgements](#acknowledgements)
- [License](#license)

<hr />

_A screenshot from the experimental Development UI in this project._

![Demo UI](./assets/images/development-ui.png)

## Running Locally

This project uses .NET Aspire for local orchestration. You can run it using Visual Studio or the command line.

### Prerequisites

- .NET 11 SDK (version selected by `global.json`)
- Aspire CLI 17.0.0 or later, matching the Aspire 17 AppHost and hosting integrations
- Node.js 20.19+ on the 20.x line, or 22.12+ (the installed Vite requirement)
- Docker Desktop (or compatible container runtime)
- Visual Studio (recent version) or Visual Studio Code

Deployment machines must meet .NET 11's CPU requirements: x86-64-v2 on x64, or LSE support on Windows Arm64.

The AppHost currently retains `Aspire.AppHost.Sdk` and `AddProject` for its existing launch/debug workflow. Aspire 17 supports these APIs with deprecation warnings. Migration to `Microsoft.NET.Sdk` and `AddDotnetProject` is a separate step because it changes project launching and coordinated builds, and the replacement does not yet support watch; see the [Aspire migration guidance](https://aspire.dev/integrations/dotnet/migrate-dotnet-project-resource/).

### Using Visual Studio

1. Open `Starlights.slnx` in Visual Studio.
2. Ensure `Starlights.AppHost` is set as the startup project with `https` as the launch profile.
3. Press **F5** to start debugging.

Once running, the Aspire Dashboard will launch automatically. From there, you can access the frontend application, backend API, and Scalar API documentation.

### Using Aspire CLI

To run the application using the Aspire CLI (see [aspire.dev](https://aspire.dev)), execute the following command in the root directory:

```bash
aspire run
```

This will start the AppHost, which orchestrates:

- **SQL Server**: A container (port `61070`)
- **Private blob storage**: A persistent Azurite emulator
- **Migrations**: Automatically applies EF Core migrations
- **Backend API**: The .NET Web API
- **Frontends**: The React/Vite builder, landing page, content manager and showcase
- **Dashboard**: The Aspire dashboard for logs and metrics

### Disposable verification environment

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

#### Repeatable browser smoke workflow

The C# [Starlights CLI](tools/starlights-cli/Starlights.Cli) is designed for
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
(or help text when requested). Agents should invoke the installed tool:

```powershell
dotnet starlights verify smoke
```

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

### Initial Setup

Aspire applies the Identity, FileManagement and Characters migrations before starting the API. Provision an account before opening the builder; there is no public registration or account-administration API.

For local development, configure the demo password once in the AppHost's user secrets.
From the repository root in PowerShell, enter the desired password at the masked prompt:

```powershell
$password = Read-Host "Demo password" -AsSecureString
$plainText = [System.Net.NetworkCredential]::new("", $password).Password
@{ "DemoAccount:Password" = $plainText } | ConvertTo-Json -Compress | dotnet user-secrets set --project src\aspire\Starlights.AppHost
Remove-Variable password, plainText
```

Start or restart the AppHost, wait for **backend** to run, then select its
**Create demo account** dashboard command. The username is `demo`. The command
automates the existing operator command in a private terminal and reports success
only when creation is confirmed; it is unavailable when publishing. The password
must meet the Identity password policy. If `demo` already exists, creation fails
without changing it. Changing the secret does not update an existing account's
password; use the [operator password-reset command](docs/reference/LOCAL-OPERATIONS.md#account-administration)
if needed.
After a timeout or cancellation, check whether the account exists before retrying.
User secrets are local development storage, not encrypted; protect access to the
machine and dashboard. Passwords are not placed in command arguments.

Sign in through the builder. See the [local operations reference](docs/reference/LOCAL-OPERATIONS.md)
for account creation, password reset, session behavior, ownership/migration
caveats and authenticated sample-content initialization.

### Frontend Dependencies

Install frontend dependencies from `src/frontend` using `npm ci`; the root lockfile covers all npm workspaces. Run `npm run build` there to build the shared packages and applications.

The frontend uses TypeScript 7 and Oxlint. Run `npm run lint` from `src/frontend` to lint every application and shared package, or use `npm run lint -w <workspace>` for one workspace. All workspaces use the shared `src/frontend/.oxlintrc.json` configuration.

Oxlint's native rules cover JavaScript/TypeScript checks, Rules of Hooks, Hook dependencies, and Fast Refresh exports. React Compiler-specific diagnostics from eslint-plugin-react-hooks are not included; this setup does not use ESLint or JavaScript lint plugins.

Browser API calls use relative `/api` paths, same-origin cookies and fresh antiforgery tokens for writes. Vite resolves its backend proxy from `VITE_API_BASE` or Aspire service discovery, preferring HTTPS when available; the standalone fallback is `http://localhost:5240`. If a standalone backend redirects HTTP to HTTPS, set `VITE_API_BASE` to its HTTPS URL instead. Production hosting must expose UI and API under one HTTPS origin. Only loopback development may use plain HTTP.

With the development API running, regenerate the typed client contracts from `src/frontend`:

```powershell
npm run generate -w @starlights/api-client -- http://localhost:5240/openapi/v1.json
```

Use the API's actual HTTP address when Aspire assigns a different port. Set `STARLIGHTS_OPENAPI_TYPESCRIPT` to the CLI script of a locally installed `openapi-typescript` 7.13.0 before running generation. The command produces TypeScript contracts from the published OpenAPI document; use the live API contract as the source for request and response shapes. [Identity.http](src/apps/Starlights.Application/Identity.http) demonstrates token, sign-in, session and sign-out requests.

### Private File Library

Open **Private files** in the signed-in account bar, or navigate to `/files`,
to upload, list, view and delete your own images. The
[private-file reference](docs/reference/LOCAL-OPERATIONS.md#private-file-library)
covers supported formats and limits, storage configuration, failure recovery
and the boundary between the library and future Character assignment.

Identity and private storage are F00 increments, not completion of the platform foundation. See the [roadmap's current-status table](docs/ROADMAP.md#current-status) for delivered Character-builder increments, verification evidence and outstanding foundation checks.

## Running Tests

The .NET solution suite, frontend tests and opt-in acceptance checks are
separate. A passing default run does not establish that skipped SQL Server or
browser journeys were exercised. For agent-driven work, follow the
[verification gates](docs/agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery)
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

Character API integration fixtures use local console logging instead of the
production Serilog OTLP exporter, avoiding collector connection and flush waits
during host disposal. Authentication, background workers and isolated databases
remain enabled.

### Character-builder acceptance

Run the API-backed [character-creation](src/tests/acceptance/Integration.Acceptance.Tests/Features/character-creation.feature)
and [class-building scenarios](src/tests/acceptance/Integration.Acceptance.Tests/Features/character-build-class.feature):

```powershell
dotnet test --project src\tests\acceptance\Integration.Acceptance.Tests\Integration.Acceptance.Tests.csproj
```

These scenarios use the shared harness with isolated storage and real cookie
authentication, not browser UI automation. The driver records the latest
successfully created Character ID in a scenario-owned
[CharactersDriverContext](src/tests/integration/drivers/Integration.Drivers.Characters/CharactersDriverContext.cs).
The same singleton is shared by the Character drivers in that scenario.
The [creation driver](src/tests/integration/drivers/Integration.Drivers.Characters/CharacterCreationDriver.cs)
owns Character creation, details and collection transport.
The [build driver](src/tests/integration/drivers/Integration.Drivers.Characters/CharacterBuildDriver.cs)
owns build-read and Choice-write transport, using the same context for convenience
reads and explicit Character IDs for multi-Character work.
The [class driver](src/tests/integration/drivers/Integration.Drivers.Characters/CharacterClassDriver.cs)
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
[diagnostics guide](tools/diagnostics/README.md) for output and comparison details.

### Test timing benchmarks

Use PowerShell 7.2 or newer to build once and benchmark the full .NET solution:

```powershell
pwsh -File .\tools\diagnostics\benchmark-tests.ps1
```

Reports and history remain in the Git-ignored `artifacts/test-benchmarks/`.
See the [diagnostics guide](tools/diagnostics/README.md) for focused runs,
comparison rules, retained output and the script's self-tests.

### Frontend tests

From `src/frontend`, run all workspace default test scripts:

```powershell
npm test --workspaces --if-present
```

The builder's Node.js suite is currently the only default workspace test script.
Confirm the expected suites executed and report failures and skips separately.
Under the [verification resource rules](docs/agentic-workflow/LOCAL-WORKFLOW.md#verification-resources),
these tests may run alongside the .NET test phase after relevant builds finish.
For concurrent QA, pass `-Profile final-qa-parallel-frontend` to the .NET QA
command to keep its measurements separate; do not use those timings as a
performance baseline. Use an uncontended run for timing comparisons.

The API client's live OpenAPI contract check and the builder's
[live envelope validator check](src/frontend/apps/builder-app/dnd-envelope-http.test.mjs)
are not included in the default workspace tests. Both are automated through the
shared integration harness. With frontend dependencies already installed and
Node.js 22.18+ on 22.x or 24+, run from the repository root:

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
storage, and uses the bundled DND F05 1.3.0 content. The runner passes random
credentials only in its child Node process environment, runs the existing scripts
with their real validator/schema assertions, reports failures, and stops the host
and deletes its storage. The category also exercises child-process failure and
timeout diagnostics. Missing Node/dependencies fail an opted-in run; without the
opt-in these .NET tests are skipped. No manually provisioned server is needed.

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

The scripts still accept `STARLIGHTS_SCHEMA_TEST_URL`,
`STARLIGHTS_SCHEMA_TEST_USERNAME` and `STARLIGHTS_SCHEMA_TEST_PASSWORD` for direct
Node invocation, but those values must refer only to an exclusively owned test
environment. They create and edit Characters, and fail when settings are missing.
Never use shared or production data. Frontend build/lint and SQL Server,
Azurite and UI/browser journeys remain separate checks.

## Architecture

Starlights is a modular monolith. The
[architecture standard](docs/standards/ARCHITECTURE.md#platform-and-modules)
owns the technology stack, module responsibilities and engineering boundaries.
The [product specification](docs/specifications/SPECIFICATION.md) defines the
target behavior; retained implementation is not proof of target compliance.

The application selects Identity, FileManagement, Character workflow and DND5E5
components with `PlatformBuilderOptions.AddComponent<T>()`. Selected components
configure services during `AddStarlightsPlatform` and the same components
configure the host during `UseStarlightsPlatform`, even when automatic discovery
is disabled. Do not combine a selected component with its direct module
registration or endpoint mapping: duplicate composition fails explicitly.
The DND5E5 component requires host-provided authored capability keys; the
host also supplies the shared content registries and catalog. The application
retains its independently declared content bindings and digest checks. Selecting
the component does not enable automatic multi-Ruleset dispatch.

## Acknowledgements

This project builds on my experience developing [Aurora](https://www.aurorabuilder.com), a character builder for Windows.

## License

This project is being developed in the open under the [MIT License](./LICENSE).
