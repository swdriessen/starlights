# Development and verification reference

## Contents

- [Disposable verification environment](#disposable-verification-environment)
  - [Repeatable browser smoke workflow](#repeatable-browser-smoke-workflow)
  - [Isolated browser E2E experiment](#isolated-browser-e2e-experiment)
- [Improvement scan](#improvement-scan)
- [SkiaSharp build outputs](#skiasharp-build-outputs)
- [Frontend dependencies](#frontend-dependencies)
- [Running tests](#running-tests)
  - [Using Visual Studio 2026](#using-visual-studio-2026)
  - [.NET CLI](#net-cli)
  - [Character-builder acceptance](#character-builder-acceptance)
  - [Final .NET QA](#final-net-qa)
  - [Test timing benchmarks](#test-timing-benchmarks)
  - [Frontend tests](#frontend-tests)
  - [Component showcase](#component-showcase)

For prerequisites and normal application startup, see [Getting started](../../README.md#getting-started).

## Disposable verification environment

From the repository root, start a separate local environment for the Character
builder using the current checkout:

```powershell
aspire start --non-interactive --isolated --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj -- --verification
aspire wait local-proxy --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj
aspire describe local-proxy --apphost src\aspire\Starlights.AppHost\Starlights.AppHost.csproj
```

Use the gateway URL reported by `aspire describe`, adding `/account` or
`/builder` as needed. Normal development uses `http://starlights.dev.localhost`
for the landing page and the same paths. Direct Vite ports are not the
shared-session origin. This mode starts a
session-scoped SQL Server, Azurite and Mailpit without the development data volumes,
applies migrations, and starts the backend, account app, builder, landing page, showcase and a
dynamic-port local proxy. It does not start the content manager or
developer tunnel. On each startup, the AppHost runs one npm workspace install and
builds the shared packages before starting frontend apps. Node.js and npm must
be available; dependency installation may require registry access. Normal
development startup uses the same preparation.
The isolated AppHost does not inherit the normal AppHost's user secrets.
Verification accounts are created by the real account registration flow and are
discarded with the session-only SQL Server and data volume.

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

See the [Starlights CLI browser smoke workflow](../../tools/starlights-cli/README.md#browser-smoke-workflow)
for installation, usage, output and cleanup.

### Isolated browser E2E experiment

The standalone [landing](../../src/tests/e2e/Integration.E2E.Tests/LandingNavigationTests.cs),
[Character creation](../../src/tests/e2e/Integration.E2E.Tests/CharacterCreationTests.cs) and
[account email](../../src/tests/e2e/Integration.E2E.Tests/AccountEmailTests.cs) tests
are a scoped experiment outside the shared in-process integration harness.
They use `DistributedApplicationTestingBuilder`
with `--verification`; no running development AppHost or preset accounts are
needed. Docker, Node.js, npm and Playwright Chromium must be available.

These existing E2E cases are temporarily ignored while they are reworked for
the gateway. The active
[account journey](../../src/tests/e2e/Integration.E2E.Tests/AccountJourneyTests.cs)
uses the shared `BrowserIntegrationTestBase` and `AspireIntegrationHost` so the
isolated Aspire and Mailpit lifecycle is owned by the integration environment.
The E2E host supplies only the browser context and test artifacts.

From the repository root:

```powershell
dotnet test --project src\tests\e2e\Integration.E2E.Tests\Integration.E2E.Tests.csproj
```

If Chromium is missing, install the browser matching the built test project:

```powershell
pwsh src\tests\e2e\Integration.E2E.Tests\bin\Debug\net11.0\playwright.ps1 install chromium
```

The landing screenshot test opens `http://landing.dev.localhost:<assigned-port>`.
Its class-scoped Aspire application and disposable SQL/Azurite containers are
disposed during class cleanup. Each test has its own browser context and
recording. The Character test owns its Aspire
application. Normal development storage and port 80 are not used. Cold
startup and migrations have a five-minute budget.

The account email test calls the API through the builder's address without a
browser. It reads links from Mailpit to confirm a registration and an address
change against SQL Server.

Each browser test opens a browser and records a WebM (1280 by 720 by default), finalized
even when navigation or an assertion fails. It attaches the recording to its results
and logs its absolute path. Recording starts after application readiness, so
container startup is not included.

The landing `Screenshots` test also attaches `landing-viewport.png` and a full-page
`landing-page.png` alongside `landing-screenshot.webm`. Screenshots disable animations during capture
and are saved in the same unique test artifact directory as the video. This test
uses a 1920-by-1080 viewport and recording. It scrolls through every image,
waits for loading and decoding, reaches the footer and returns to the top before
capturing the viewport first and then the full page. Broken images fail the test instead of producing an
incomplete capture. This
captures visual evidence; it does not compare against an approved image baseline.

The project-local [E2E host builder](../../src/tests/e2e/Integration.E2E.Tests/Hosting/E2EHostBuilder.cs)
uses `WithLandingApp()` or `WithBuilderApp()` to select an endpoint and its
readiness checks, and configures the viewport and recording filename.
`BuildApplicationAsync` starts the class-owned application; `BuildAsync` starts an
isolated verification AppHost or opens Chromium against a supplied application or
`IIntegrationHost`. Use `host.GetPage<TPage>()` for registered page objects. Dispose the returned host with
`await using` to finalize and attach the video and release all owned resources;
the class owns disposal of a supplied application. Failed startup also cleans up
resources acquired so far. The
[page objects](../../src/tests/e2e/Integration.E2E.Tests/Pages)
own navigation and locators, while scenario assertions remain in each test.

`WithDashboard()` opts into an authenticated dashboard on dynamic loopback ports
and re-enables interactivity, which Aspire's testing defaults disable.
The Character test creates a generated test account through the integration
host, signs in through the Character builder, and selects
**Adventurer / SRD 5.2.1 catalog v3.0.0**, creates a Character and reopens it to
verify persistence. It makes no Element selections and attaches
`create-adventurer.webm`.

## Improvement scan

See the [Starlights CLI improvement scan](../../tools/starlights-cli/README.md#improvement-scan)
for prerequisites, options and reports.

## SkiaSharp build outputs

[Directory.Build.targets](../../Directory.Build.targets) excludes SkiaSharp's
native Windows debug symbols from resolved build and publish assets. These
large symbols would otherwise be copied into every consuming application and
test output. Native SkiaSharp libraries for all restored platforms remain
available; image decoding and managed debugging symbols are unchanged.

Debugging inside native SkiaSharp code requires the matching symbols from the
restored `SkiaSharp.NativeAssets.Win32` package in the NuGet global packages
folder. Package restore still downloads those symbols; this exclusion reduces
output copies, not the package cache.

## Frontend Dependencies

Install frontend dependencies from `src/frontend` using `npm ci`; the root lockfile covers all npm workspaces. Run `npm run build` there to build the shared packages and applications.

The frontend uses TypeScript 7 and Oxlint. Run `npm run lint` from `src/frontend` to lint every application and shared package, or use `npm run lint -w <workspace>` for one workspace. All workspaces use the shared `src/frontend/.oxlintrc.json` configuration.

Oxlint's native rules cover JavaScript/TypeScript checks, Rules of Hooks, Hook dependencies, and Fast Refresh exports. React Compiler-specific diagnostics from eslint-plugin-react-hooks are not included; this setup does not use ESLint or JavaScript lint plugins.

Browser API calls use relative `/api` paths, same-origin cookies and fresh antiforgery tokens for writes. Vite resolves its backend proxy from `VITE_API_BASE` or Aspire service discovery, preferring HTTPS when available; the standalone fallback is `http://localhost:5240`. If a standalone backend redirects HTTP to HTTPS, set `VITE_API_BASE` to its HTTPS URL instead. Production hosting must expose UI and API under one HTTPS origin. Only loopback development may use plain HTTP.

With the development API running, regenerate the typed client contracts from `src/frontend`:

```powershell
npm run generate -w @starlights/api-client -- http://localhost:5240/openapi/v1.json
```

Use the API's actual HTTP address when Aspire assigns a different port. Set `STARLIGHTS_OPENAPI_TYPESCRIPT` to the CLI script of a locally installed `openapi-typescript` 7.13.0 before running generation. The command produces TypeScript contracts from the published OpenAPI document; use the live API contract as the source for request and response shapes. [Identity.http](../../src/apps/Starlights.Application/Identity.http) demonstrates token, session and self-service account requests.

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
Self-service account journeys use `AccountDriver`. `WithIntegrationEmailInbox()` turns
registration on and captures messages instead of sending them.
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
[CharactersDriverContext](../../src/testing/drivers/Integration.Drivers.Characters/CharactersDriverContext.cs).
The same singleton is shared by the Character drivers in that scenario.
The [creation driver](../../src/testing/drivers/Integration.Drivers.Characters/CharacterCreationDriver.cs)
owns Character creation, details and collection transport.
The [build driver](../../src/testing/drivers/Integration.Drivers.Characters/CharacterBuildDriver.cs)
owns build-read and Choice-write transport, using the same context for convenience
reads and explicit Character IDs for multi-Character work.
The [class driver](../../src/testing/drivers/Integration.Drivers.Characters/CharacterClassDriver.cs)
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

The account and builder Node.js suites run as default workspace test scripts.
Confirm the expected suites executed and report failures and skips separately.
Under the [verification resource rules](../agentic-workflow/LOCAL-WORKFLOW.md#verification-resources),
these tests may run alongside the .NET test phase after relevant builds finish.
For concurrent QA, pass `-Profile final-qa-parallel-frontend` to the .NET QA
command to keep its measurements separate; do not use those timings as a
performance baseline. Use an uncontended run for timing comparisons.

The opt-in [browser contract tests](../../src/testing/harness/Starlights.Integration.Harness.Tests/BrowserContractTests.cs)
are not included in the default workspace tests. They reference frontend Node
scripts that are absent from this checkout, so the corresponding checks fail
until those scripts are restored or the tests are updated. With frontend
dependencies installed and Node.js 22.18+ on 22.x or 24+, the category can be
run from the repository root:

```powershell
$previous = $env:STARLIGHTS_RUN_BROWSER_CONTRACTS
try {
    $env:STARLIGHTS_RUN_BROWSER_CONTRACTS = '1'
    dotnet test --project src/testing/harness/Starlights.Integration.Harness.Tests/Starlights.Integration.Harness.Tests.csproj `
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

### Component showcase

Open the **app-showcase** endpoint reported by Aspire. Its sidebar groups the
shared landing, Character builder and core component examples. The sidebar
toggle collapses desktop navigation and opens a navigation drawer on mobile;
Ctrl/Cmd+B also toggles it.

Each example has **Preview** and **Code** tabs. Code displays the actual example
source, rather than a separately maintained snippet. The preview uses a
same-origin iframe so **Desktop** (the available canvas width) and
**Mobile** (up to 390px wide) exercise real viewport media queries.
Preview height follows the content, including padding, up to 800px on desktop
and 844px on mobile. It updates when content or preview width changes.
Both modes fit the canvas without horizontal scrolling; mobile previews shrink
to fit narrow windows. Long examples scroll vertically inside the preview.
Padding and a dotted background keep component edges visible. AdventureCallout
shows character- and campaign-themed examples in separate stacked containers,
using different artwork and copy. Each has its own Preview/Code tabs and
desktop/mobile width controls.
The theme control synchronizes the shell and preview through the shared
ThemeProvider; approved landing examples retain their charcoal-and-gold theme.
Links between registered examples, such as the footer's Tools link, select that
example in the outer showcase. Placeholder links stay within the current preview.

With the development showcase open at desktop width, run its focused browser
check in the browser console:

```javascript
await (await import("/showcase.browser.mjs")).verifyShowcaseWorkbench()
```

This checks tabs, selected-example code, desktop/mobile navigation breakpoints,
preview padding, theme synchronization and desktop sidebar collapse. Below
768px browser width, run `verifyShowcaseMobileNavigation()` from the same
module to check the drawer, selection/dismissal and contained mobile preview.
Run `verifyShowcaseExampleNavigation()` from the same module to check cross-example
links and placeholder-link isolation.
The module also exports `verifyShowcasePreviewFit()`,
`verifyShowcasePreviewHeight()` and `verifyAdventureCalloutVariants()` for
the canvas fit, content-sized height limits and alternate callout examples.
`verifyCharacterSplitVariant()` checks that the split character cards keep
their illustration, details and actions in place at every size and width, and
that selection shows the outline and heart.
