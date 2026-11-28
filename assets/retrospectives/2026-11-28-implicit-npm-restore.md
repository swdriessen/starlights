# Implicit npm restoration during a .NET no-restore build

## What happened

During C7, `dotnet build Starlights.slnx --no-restore` ran against an isolated
snapshot. The solution includes `Starlights.Builder.React.esproj`, using
`Microsoft.VisualStudio.JavaScript.Sdk`. Its build output reported “Restoring
dependencies using 'npm'” and then “added 517 packages.” The .NET
`--no-restore` option did not prevent that separate JavaScript SDK action.

The solution build also failed in `Modules.Characters.Endpoints`: its copied
`project.assets.json` lacked the OpenAPI dependency graph, producing four
compiler errors. The C7 stop condition was followed; tests and subsequent
frontend/API/browser checks were not run.

## Impact

The required full solution build did not pass, and the execution could not be
reported as a no-restore run across all solution project types. npm-created
dependencies remained inside the isolated temporary checkout. No source was
changed.

## Evidence and cause

- The exact build command included `--no-restore`.
- The solution listing included a JavaScript `.esproj` alongside its C# projects.
- The JavaScript SDK emitted the npm-restore message and package-count summary.
- Preflight had confirmed that C# restore files and package directories existed,
  but not that the endpoint project's assets graph contained its declared
  OpenAPI dependencies.

The root cause was treating the .NET restore switch and package-directory
presence as sufficient safeguards for a mixed-language solution. They do not
govern the JavaScript SDK's npm target or validate a NuGet assets dependency
graph.

## Candidate improvements

- Extend the C7 preflight checklist to inventory every solution project type
  and inspect its build/restore targets. Treat `--no-restore` as scoped to .NET
  restore; require an explicit, verified opt-out for any implicit npm restore.
  If that opt-out cannot be established from the installed SDK, stop before
  invoking the full solution build.
- Validate copied NuGet assets semantically, including the endpoint project's
  declared OpenAPI references, not only file presence and cached package
  directories. Stop before build if the graph is incomplete and restore is
  prohibited.
- Add a regression to the verification guidance: a mixed `.slnx` no-restore
  build must not start npm restoration, and its output should be checked for
  restore activity before proceeding to tests.
