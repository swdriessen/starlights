# Project Starlights

This is a work-in-progress project intended as an online toolset to enhance tabletop role‑playing games. Its initial focus is creating characters for Dungeons & Dragons in the form of an online version of [Aurora](https://www.aurorabuilder.com), which was my original creation years ago.

If you'd like to see this project grow, please consider giving it a star :star: — thank you!

There is no public-facing website hosted for this project at this time, and more details will be shared as development progresses.

Start with the [documentation index](docs/README.md) for product contracts,
current delivery status and implementation references.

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

### Initial Setup

Aspire applies the Identity, FileManagement, Elements and Characters migrations before starting the API. Provision an account before opening the builder; there is no public registration or account-administration API.

The Characters migration host explicitly runs without an authenticated user. It can construct the ownership-aware persistence services for schema migration without impersonating an account or bypassing ownership checks for Character operations.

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
password; use the operator password-reset command below if needed.
After a timeout or cancellation, check whether the account exists before retrying.
User secrets are local development storage, not encrypted; protect access to the
machine and dashboard. Passwords are not placed in command arguments.

From a private operator terminal, supply the SQL Server connection string for the same database used by Aspire through `ConnectionStrings__starlights-db` (or an operator-managed configuration provider). Do not commit credentials or pass passwords as command arguments:

```powershell
${env:ConnectionStrings__starlights-db} = "<operator-connection-string>"
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts create <username>
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts reset-password <username>
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts disable <username>
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts enable <username>
```

Create and reset prompt for the password twice without echoing it; redirected password input is rejected. Passwords must satisfy ASP.NET Core Identity's default password policy. Accounts require a unique username, but no email or profile.

Sign in through the builder. Sessions have an eight-hour inactivity timeout and no remember-me option. Application restarts preserve valid sessions; sign-out revokes only the current session, while password reset and disabling revoke every account session by the next API request. Re-enabling requires a new sign-in. Keep the database, its persisted authentication keys and its backups private to the application and authorized operators.

The retained Character routes now require sign-in and enforce owner isolation, including lists and nested selections. The ownership migration leaves pre-existing ownerless development Characters inaccessible rather than assigning them to an arbitrary account. Reset disposable development data if needed; new Characters receive the authenticated user's stable GUID. This is a security adapter for the retained model, not the target Character redesign.

To initialize sample content, use the authenticated `POST /api/elements/initialize` request in [Identity.http](src/apps/Starlights.Application/Identity.http) after signing in and obtaining a fresh antiforgery token. Initialization is no longer a state-changing GET or an anonymous Aspire dashboard action.

### Frontend Dependencies

Install frontend dependencies from `src/frontend` using `npm ci`; the root lockfile covers all npm workspaces. Run `npm run build` there to build the shared packages and applications.

The frontend uses TypeScript 7 and Oxlint. Run `npm run lint` from `src/frontend` to lint every application and shared package, or use `npm run lint -w <workspace>` for one workspace. All workspaces use the shared `src/frontend/.oxlintrc.json` configuration.

Oxlint's native rules cover JavaScript/TypeScript checks, Rules of Hooks, Hook dependencies, and Fast Refresh exports. React Compiler-specific diagnostics from eslint-plugin-react-hooks are not included; this setup does not use ESLint or JavaScript lint plugins.

Browser API calls use relative `/api` paths, same-origin cookies and fresh antiforgery tokens for writes. Vite resolves its backend proxy from `VITE_API_BASE` or Aspire service discovery, preferring HTTPS when available; the standalone fallback is `http://localhost:5240`. If a standalone backend redirects HTTP to HTTPS, set `VITE_API_BASE` to its HTTPS URL instead. Production hosting must expose UI and API under one HTTPS origin. Only loopback development may use plain HTTP.

With the development API running, regenerate the typed client contracts from `src/frontend`:

```powershell
npm run generate -w @starlights/api-client -- http://localhost:5240/openapi/v1.json
```

Use the API's actual HTTP address when Aspire assigns a different port. Generation produces TypeScript contracts from the published OpenAPI document and the JSON schema used by the DND envelope runtime validator. Character features also validate conditional response rules before displaying results; see the [Truesight compatibility contract](src/frontend/packages/api-client/TRUESIGHT-COMPATIBILITY.md). The pinned generator runs with its own TypeScript 5 peer via `npm exec`, isolated from the application's TypeScript 7. Commit both generated outputs alongside endpoint changes. [Identity.http](src/apps/Starlights.Application/Identity.http) demonstrates token, sign-in, session and sign-out requests.

### Private File Library

Open **Private files** in the signed-in account bar, or navigate to `/files`. Upload, list, view and permanently delete your own PNG, JPEG and WebP images. Images must be at most 5 MiB and 4096 pixels per side; animated images, SVG and malformed content are rejected. Originals, including embedded metadata, are preserved rather than sanitized or re-encoded. Uploading again creates a new file identifier.

`Modules.FileManagement` owns SQL metadata in `file_management` and private blob content. Aspire supplies the `files` storage connection, starts a persistent Azurite emulator and waits for the FileManagement migration worker. The emulator skips API-version-header checks because the current Azure SDK is newer than its supported version list; this setting applies only to local emulation. The worker creates the `private-files` container without public access and fails startup if an existing container is public.

Outside Aspire, supply both `ConnectionStrings__starlights-db` and `ConnectionStrings__files` privately to the FileManagement migration worker and API. Run `Modules.FileManagement.MigrationService` before starting the API. Keep storage credentials and service endpoints out of frontend configuration and source control. Browsers receive only authenticated same-origin `/api/files/{id}/content` addresses, never blob URLs or SAS tokens.

The upload transport is JSON with `fileName` and base64 `contentBase64`. The decoded limit remains 5 MiB; the HTTP body limit is 8 MiB to accommodate base64 and JSON overhead. Lists are owner-filtered, stably ordered and bounded to 50 entries per page. [Files.http](src/apps/Starlights.Application/Files.http) demonstrates the Minimal API requests.

Deletion first records its intent in SQL, then removes the blob and metadata. An interrupted deletion remains visible as pending, cannot serve content and can be retried after reconnecting or restarting. Failed upload metadata writes trigger blob cleanup; if cleanup also fails, both errors and the opaque file identifier are logged for operator recovery. Check these explicit errors rather than assuming a failed request completed.

This is a standalone private image library. Character assignment and protection against deleting referenced files are deferred together; do not inject these identifiers into the retained portrait-URL field. Quotas, sharing and additional file formats remain future work.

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

### Test timing benchmarks

Use PowerShell 7.2 or newer to build once and benchmark the full .NET solution:

```powershell
pwsh -File .\tools\diagnostics\benchmark-tests.ps1
```

Reports and history remain in the Git-ignored `artifacts/test-benchmarks/`.
See the [diagnostics guide](tools/diagnostics/README.md) for focused runs,
comparison rules, retained output and the script's self-tests.

### Frontend tests

From `src/frontend`, run the builder's Node.js tests separately:

```powershell
npm test -w builder-app
```

The API client's live OpenAPI contract check requires an exclusively owned,
running [isolated Character browser fixture](docs/reference/REFERENCE-BUILD-API.md#isolated-browser-fixture).
Set `STARLIGHTS_SCHEMA_TEST_URL`, `STARLIGHTS_SCHEMA_TEST_USERNAME` and
`STARLIGHTS_SCHEMA_TEST_PASSWORD` in the test process environment for that
fixture, then run from `src/frontend`:

```powershell
npm run test:openapi-http -w @starlights/api-client
```

This check creates and edits test Characters; do not point it at a shared or
production environment. It fails when the fixture settings are missing.
Frontend build and lint remain separate checks described above.

## Architecture

The project follows a **Modular Monolith** architecture, organized by business capability:

- **Elements Module**: Manages game data (classes, abilities, features, rules).
- **Characters Module**: Handles character creation and management.
- **Identity Module**: Owns local accounts, credentials, durable cookie sessions and shared authenticated-user integration.
- **FileManagement Module**: Owns private file identifiers, owner-filtered metadata and immutable blob content; consumers own the meaning of file references.
- **Platform Layer**: Provides shared infrastructure (hosting, logging, data, eventing).

Each module is self-contained with its own domain logic, data persistence, and API endpoints.

## Acknowledgements

This project builds on my experience developing [Aurora](https://www.aurorabuilder.com), a character builder for Windows.

## License

This project is being developed in the open under the [MIT License](./LICENSE).
