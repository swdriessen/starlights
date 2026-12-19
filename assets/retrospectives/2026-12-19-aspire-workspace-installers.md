# Aspire workspace installers during verification

## What happened and impact

During a verification-mode startup on 2026-12-19, Aspire launched npm
installers for multiple frontend apps sharing one workspace. The landing-page
installer failed with a symlink `EEXIST` error. A later frontend build could not
find the TypeScript compiler. The relationship between the installer failure
and the missing compiler link was not independently established.

Verification mode was narrowed to the builder and configured not to run its
resource installer. After the missing-compiler failure, the workspace
dependencies were restored from the lockfile; the frontend build, lint and
default tests then ran. The normal development AppHost installer behavior was
not changed.

## Evidence and analysis

- The AppHost defines the frontend resources in
  [AppHost.cs](../../src/aspire/Starlights.AppHost/AppHost.cs); the npm
  workspaces are defined in [package.json](../../src/frontend/package.json).
- The first startup's Aspire installer log reported the `EEXIST` failure.
  Those local session logs are nonportable.
- The affected AppHost mode's startup and later frontend checks were observed
  in this session. A standalone reproduction of the installer race and the
  earlier compiler-link state is unavailable.

## Candidate improvements

### Inspect implicit workspace installation

- **Proposal:** Before launching multiple JavaScript resources against a shared
  workspace, check whether their Aspire installers will run concurrently and
  whether automatic installation is permitted for the task.
- **Rationale:** An AppHost launch can otherwise modify dependencies or run
  competing installers even when the intent is only to verify an application.
- **Verification:** Exercise a shared-workspace AppHost with dependencies
  present and missing; confirm resource installation behavior is explicit and
  does not launch conflicting installs.
- **Outcome:** Pending
- **Outcome evidence:** Unknown.
