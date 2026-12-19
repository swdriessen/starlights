# Local account and file operations

## Contents

- [Account administration](#account-administration)
  - [Sessions and ownership](#sessions-and-ownership)
  - [Sample content](#sample-content)
- [Private file library](#private-file-library)

Use the [local setup instructions](../../README.md#getting-started) to start Aspire
and provision a demo account. This reference describes the current account and
private-file operations, not completion of the target Character redesign.
Run the operator commands below from the repository root in PowerShell.
After a timeout or cancellation of the dashboard account-creation command,
check whether the account exists before retrying.

## Account administration

The Characters migration host explicitly runs without an authenticated user. It can construct the ownership-aware persistence services for schema migration without impersonating an account or bypassing ownership checks for Character operations.

From a private operator terminal, supply the SQL Server connection string for the same database used by Aspire through `ConnectionStrings__starlights-db` (or an operator-managed configuration provider). Do not commit credentials or pass passwords as command arguments:

```powershell
${env:ConnectionStrings__starlights-db} = "<operator-connection-string>"
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts create <username>
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts reset-password <username>
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts disable <username>
dotnet run --project src\apps\Starlights.Application --no-launch-profile -- accounts enable <username>
```

Create and reset prompt for the password twice without echoing it; redirected password input is rejected. Passwords must satisfy ASP.NET Core Identity's default password policy. Accounts require a unique username, but no email or profile.

### Sessions and ownership

The [Identity endpoint composition](../../src/modules/identity/Modules.Identity/Features/IdentityEndpoints.cs)
registers four operation slices under
[`Features`](../../src/modules/identity/Modules.Identity/Features/):
`Antiforgery`, `SignIn`, `Session` and `SignOut`. Each slice owns its endpoint
and any operation-specific request or response contracts; session services
and API protection remain shared.

Sign in through the builder. Sessions have an eight-hour inactivity timeout and no remember-me option. Application restarts preserve valid sessions; sign-out revokes only the current session, while password reset and disabling revoke every account session by the next API request. Re-enabling requires a new sign-in. Keep the database, its persisted authentication keys and its backups private to the application and authorized operators.

The retained Character routes now require sign-in and enforce owner isolation, including lists and nested selections. The ownership migration leaves pre-existing ownerless development Characters inaccessible rather than assigning them to an arbitrary account. Reset disposable development data if needed; new Characters receive the authenticated user's stable GUID. This is a security adapter for the retained model, not the target Character redesign.

### Sample content

The application loads its Ruleset-based Character content from bundled content packs. The retained Elements catalog and its initialization endpoint are not registered by the application.

## Private file library

Open **Private files** in the signed-in account bar, or navigate to `/files`. Upload, list, view and permanently delete your own PNG, JPEG and WebP images. Images must be at most 5 MiB and 4096 pixels per side; animated images, SVG and malformed content are rejected. Originals, including embedded metadata, are preserved rather than sanitized or re-encoded. Uploading again creates a new file identifier.

`Modules.FileManagement` owns SQL metadata in `file_management` and private blob content. Aspire supplies the `files` storage connection, starts a persistent Azurite emulator and waits for the FileManagement migration worker. The emulator skips API-version-header checks because the current Azure SDK is newer than its supported version list; this setting applies only to local emulation. The worker creates the `private-files` container without public access and fails startup if an existing container is public.

Outside Aspire, supply both `ConnectionStrings__starlights-db` and `ConnectionStrings__files` privately to the FileManagement migration worker and API. Run `Modules.FileManagement.MigrationService` before starting the API. Keep storage credentials and service endpoints out of frontend configuration and source control. Browsers receive only authenticated same-origin `/api/files/{id}/content` addresses, never blob URLs or SAS tokens.

The upload transport is JSON with `fileName` and base64 `contentBase64`. The decoded limit remains 5 MiB; the HTTP body limit is 8 MiB to accommodate base64 and JSON overhead. Lists are owner-filtered, stably ordered and bounded to 50 entries per page. [Files.http](../../src/apps/Starlights.Application/Files.http) demonstrates the Minimal API requests.

Deletion first records its intent in SQL, then removes the blob and metadata. An interrupted deletion remains visible as pending, cannot serve content and can be retried after reconnecting or restarting. Failed upload metadata writes trigger blob cleanup; if cleanup also fails, both errors and the opaque file identifier are logged for operator recovery. Check these explicit errors rather than assuming a failed request completed.

This is a standalone private image library. Character assignment and protection against deleting referenced files are deferred together; do not inject these identifiers into the retained portrait-URL field. Quotas, sharing and additional file formats remain future work.
