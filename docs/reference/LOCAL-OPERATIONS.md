# Local account and file operations

## Contents

- [Account administration](#account-administration)
  - [Self-service accounts](#self-service-accounts)
  - [Email delivery](#email-delivery)
  - [Account settings](#account-settings)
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

Create and reset prompt for the password twice without echoing it; redirected password input is rejected. Passwords must satisfy the configured [password policy](#account-settings). Operator-created accounts require a unique username, but no email or profile. Without an email address, only the operator can reset the password. A signed-in user can add an address through `change-email`.

### Self-service accounts

Use `/account` on the shared application origin to sign in, register and manage
an account. [Identity.http](../../src/apps/Starlights.Application/Identity.http)
also demonstrates the `/api/identity` requests.

| Operation | Purpose |
| --- | --- |
| `register` | Create an account and send a confirmation link. Returns 403 while registration is off. |
| `confirm-email` | Confirm the address with the emailed token and the registration password. |
| `resend-confirmation` | Send another confirmation link. |
| `forgot-password`, `reset-password` | Send a reset link, then set a new password with its token. |
| `change-password` | Change the signed-in account's password and end its other sessions. |
| `change-email`, `confirm-email-change` | Send a link to a new address, then apply it and end every session. |

Emailed links open `/account/confirm-email`, `/account/reset-password` or
`/account/confirm-email-change` on the shared application origin. Opening a
link does not submit it. The confirmation form also requires the registration
password.

The [self-service account contract](../specifications/SPECIFICATION.md#self-service-accounts-and-account-email) defines the behavior.

### Email delivery

Aspire always starts [Mailpit](https://mailpit.axllent.org/), turns registration on and sends account email only to Mailpit, in Debug and Release. Open the **mailpit** resource's HTTP address from the Aspire dashboard to read messages. Mailpit does not forward them, and its messages are lost when its container is removed.

Outside Aspire, `Email:Delivery` selects one of these modes:

| Mode | Behavior |
| --- | --- |
| `None` (default) | Discards messages and logs a warning without their content. |
| `Mailpit` | Sends to the `mailpit` connection string, for example `endpoint=smtp://localhost:1025`. The application does not start if the server is not on the local machine. |
| `Smtp` | Sends real email over an encrypted connection, only to permitted recipients. |

To send real email from the application running without Aspire, set these values in its user secrets or another private configuration provider, never in source control:

```json
{
  "Email": {
    "Delivery": "Smtp",
    "From": "Starlights <no-reply@your-domain.example>",
    "AllowedRecipients": [ "you@example.com", "*@your-team.example" ],
    "Smtp": { "Host": "smtp.your-provider.example", "Port": 587, "Username": "<username>", "Password": "<password>" }
  },
  "Identity": {
    "Registration": { "Enabled": true },
    "Links": { "PublicBaseUrl": "https://your-site.example/account" }
  }
}
```

- An empty `AllowedRecipients` list permits nobody. Registration and address changes reject other addresses, and every message is checked again before sending.
- `Email:AllowAnyRecipient` removes this protection. Set it to `true` only for a live deployment.
- Port 587 uses STARTTLS. For a server that expects TLS immediately, usually on port 465, set `Email:Smtp:UseImplicitTls` to `true`.
- Delivery is attempted once. After a failure or restart, request another message.

### Account settings

| Setting | Default |
| --- | --- |
| `Identity:Registration:Enabled` | `false`; Aspire sets `true` |
| `Identity:SignIn:RequireConfirmedAccount` | `true`; accounts without an email address are exempt |
| `Identity:Links:PublicBaseUrl` | None; required for `Mailpit` and `Smtp` |
| `Identity:Links:ConfirmationLifetime` | `1.00:00:00` (24 hours) |
| `Identity:Links:PasswordResetLifetime` | `01:00:00` |
| `Identity:Limits:RequestsPerMinute` | `30` self-service requests per client IP address |
| `Identity:Limits:MessagesPerAddress`, `MessageWindow` | `5` per `00:15:00` for each address and kind of message |
| `Identity:Password:*`, `Identity:Lockout:*` | ASP.NET Core Identity's [password](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.identity.passwordoptions) and [lockout](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.identity.lockoutoptions) defaults |

Limits are kept in memory for each application instance and reset on restart. Behind a reverse proxy, all clients share the proxy's address and therefore one request limit. Setting `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` uses the address the proxy forwards; do this only when clients cannot reach the backend directly, because they could otherwise forge that address and avoid the limit.

### Sessions and ownership

The [Identity endpoint composition](../../src/modules/identity/Modules.Identity/Features/IdentityEndpoints.cs)
registers one operation slice for each endpoint under
[`Features`](../../src/modules/identity/Modules.Identity/Features/). Each slice owns its endpoint
and any operation-specific request or response contracts; session services
and API protection remain shared.

Sign in through the account app with a username or email address. The gateway
serves the account app, builder and API on one origin so their host-only session
cookie is shared. Sessions have an eight-hour inactivity timeout and no remember-me option. Application restarts preserve valid sessions; sign-out revokes only the current session, while a password reset, an email address change and disabling revoke every account session by the next API request. Changing the password keeps only the current session. Re-enabling requires a new sign-in. Keep the database, its persisted authentication keys and its backups private to the application and authorized operators.

The retained Character routes now require sign-in and enforce owner isolation, including lists and nested selections. The ownership migration leaves pre-existing ownerless development Characters inaccessible rather than assigning them to an arbitrary account. Reset disposable development data if needed; new Characters receive the authenticated user's stable GUID. This is a security adapter for the retained model, not the target Character redesign.

### Sample content

The application loads its Ruleset-based Character content from bundled content packs. The retained Elements catalog and its initialization endpoint are not registered by the application.

## Private file library

Open **Private files** in the signed-in builder account bar, or navigate to `/builder/files`. Upload, list, view and permanently delete your own PNG, JPEG and WebP images. Images must be at most 5 MiB and 4096 pixels per side; animated images, SVG and malformed content are rejected. Originals, including embedded metadata, are preserved rather than sanitized or re-encoded. Uploading again creates a new file identifier.

`Modules.FileManagement` owns SQL metadata in `file_management` and private blob content. Aspire supplies the `files` storage connection, starts a persistent Azurite emulator and waits for the FileManagement migration worker. The emulator skips API-version-header checks because the current Azure SDK is newer than its supported version list; this setting applies only to local emulation. The worker creates the `private-files` container without public access and fails startup if an existing container is public.

Outside Aspire, supply both `ConnectionStrings__starlights-db` and `ConnectionStrings__files` privately to the FileManagement migration worker and API. Run `Modules.FileManagement.MigrationService` before starting the API. Keep storage credentials and service endpoints out of frontend configuration and source control. Browsers receive only authenticated same-origin `/api/files/{id}/content` addresses, never blob URLs or SAS tokens.

The upload transport is JSON with `fileName` and base64 `contentBase64`. The decoded limit remains 5 MiB; the HTTP body limit is 8 MiB to accommodate base64 and JSON overhead. Lists are owner-filtered, stably ordered and bounded to 50 entries per page. [Files.http](../../src/apps/Starlights.Application/Files.http) demonstrates the Minimal API requests.

Deletion first records its intent in SQL, then removes the blob and metadata. An interrupted deletion remains visible as pending, cannot serve content and can be retried after reconnecting or restarting. Failed upload metadata writes trigger blob cleanup; if cleanup also fails, both errors and the opaque file identifier are logged for operator recovery. Check these explicit errors rather than assuming a failed request completed.

This is a standalone private image library. Character assignment and protection against deleting referenced files are deferred together; do not inject these identifiers into the retained portrait-URL field. Quotas, sharing and additional file formats remain future work.
