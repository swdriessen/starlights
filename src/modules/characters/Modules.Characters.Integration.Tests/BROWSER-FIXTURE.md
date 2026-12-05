# Interactive Character browser fixture

This opt-in test keeps the shared integration harness's real HTTP host alive
for an independent browser session. It uses real cookies and antiforgery,
isolated SQLite and file storage, an ephemeral loopback port, and a temporary
account. It does not start the frontend or automate acceptance.

The normal `1.3.0` pin uses the production catalog. The `1.2.0` mode uses
the existing test catalog with the actual bundled 1.2 content, so creation
offers that pin instead of the newest one. Start a separate fixture for each
pin; data is not shared across runs. Create current-build Characters; this
is not an old-build save migration.

## Start the backend

From the repository root in an exclusive checkout, build the test project:

```powershell
dotnet build src/modules/characters/Modules.Characters.Integration.Tests/Modules.Characters.Integration.Tests.csproj --no-restore --nologo -p:ShouldRunNpmInstall=false
```

In the same PowerShell window, choose `1.2.0` for the generic fallback or
`1.3.0` for the normal production catalog. Use a fresh, private rendezvous
directory for every run. Keep the printed credentials private and do not use
an existing account or password.

```powershell
$fixture = Join-Path ([System.IO.Path]::GetTempPath()) ("starlights-browser-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $fixture
$env:STARLIGHTS_BROWSER_FIXTURE = "1"
$env:STARLIGHTS_FIXTURE_READY = Join-Path $fixture "ready.json"
$env:STARLIGHTS_FIXTURE_STOP = Join-Path $fixture "stop"
$env:STARLIGHTS_FIXTURE_PIN = "1.2.0"
Remove-Item Env:STARLIGHTS_FIXTURE_SECONDS -ErrorAction SilentlyContinue
$env:STARLIGHTS_FIXTURE_USERNAME = "browser-" + [guid]::NewGuid().ToString("N")
$env:STARLIGHTS_FIXTURE_PASSWORD = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)) + "-aA1!"
Write-Host "Rendezvous: $fixture"
Write-Host "Username: $env:STARLIGHTS_FIXTURE_USERNAME"
Write-Host "Password: $env:STARLIGHTS_FIXTURE_PASSWORD"
dotnet test --project src/modules/characters/Modules.Characters.Integration.Tests/Modules.Characters.Integration.Tests.csproj --no-build --no-restore --filter "FullyQualifiedName~CharacterBrowserFixtureTests.RunIsolatedBrowserFixture" --results-directory $fixture --report-trx
```

The command remains running until signalled. In a second PowerShell window,
set `$fixture` to the printed rendezvous path. Wait until `ready.json`
contains valid JSON, rather than assuming that file creation means startup
completed. `origin` is the backend URL and `dataDirectory` is the
harness-owned temporary storage. A failed startup can leave an empty
readiness file; check the runner output instead of waiting indefinitely.
Existing readiness files are never overwritten.

## Start the frontend and exercise the journey

With frontend dependencies already installed, run this from the repository
root in a separate window after the backend is ready:

```powershell
$fixture = "<printed rendezvous path>"
$ready = Get-Content -Raw (Join-Path $fixture "ready.json") | ConvertFrom-Json
$env:VITE_API_BASE = $ready.origin
$env:BROWSER = "none"
Set-Location src/frontend/apps/builder-app
node ../../node_modules/vite/bin/vite.js --host 127.0.0.1 --port 0 --strictPort
```

Open the loopback URL printed by Vite in an isolated browser profile, sign in
with the temporary account, and select the Fighter and Champion progression
content at the intended pin. The 1.3 catalog also offers other content, so
check the selection. Create and edit through the UI; inspect browser console
and network responses. No API responses are mocked. Browser checks of
mastery, fallback and persistence remain the independent reviewer's work.

## Stop and verify cleanup

Close the browser session and stop the Vite process you started. In another
window signal the test using its own rendezvous path:

```powershell
New-Item -ItemType File -Path (Join-Path $fixture "stop")
```

Wait for the test runner to exit successfully before verifying that the
backend URL no longer responds and `$ready.dataDirectory` no longer exists.
The fixture has a 30-minute maximum, or a shorter `STARLIGHTS_FIXTURE_SECONDS`
from 1 through 1800; expiry fails the test and disposes the host. Normal
failure and cancellation also dispose it. Abrupt process termination can
prevent cleanup: inspect the recorded directory and listener, and clean up
only resources confirmed to belong to that run. The rendezvous directory and
its reports are caller-owned, not deleted by the launcher.
