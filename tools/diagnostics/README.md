# Repository Diagnostics

## Test timing benchmarks

Use PowerShell 7.2 or newer to build once and benchmark the full .NET solution.
Run these commands from the repository root:

```powershell
pwsh -File .\tools\diagnostics\benchmark-tests.ps1
```

Each invocation creates a unique folder under the Git-ignored
`artifacts/test-benchmarks/`, containing:

- `run.json`: per-test durations/outcomes, module elapsed times, separate
  build/restore and test wall times, counts and execution metadata.
- `summary.md`: slowest tests, module timings, recent comparable history,
  largest improvements/regressions and added/removed tests.
- `build.log`, `test.log` and original per-module TRX reports.

History is retained locally; the script never deletes earlier runs. Keep or back
up this folder if you want long-term trends. Logs and TRX files can contain
fixture diagnostics; review them before sharing.

For a focused benchmark, select a project and optionally an MSTest filter:

```powershell
pwsh -File .\tools\diagnostics\benchmark-tests.ps1 `
  -Project src\modules\characters\Modules.Characters.Tests\Modules.Characters.Tests.csproj `
  -Filter "FullyQualifiedName~FeatAbilityIncreaseCalculatorTests"
```

Defaults are `-Configuration Debug`, `-MaxParallelTestModules 1` and
`-Profile default`. Module parallelism does not override parallelization within
each test assembly. Use `-OutputDirectory` to choose another retained location;
an output directory inside the checkout must be Git-ignored.

Comparisons use the latest five successful, source-stable runs with matching
machine/OS/architecture, SDK/PowerShell, configuration, target/filter, module
parallelism, profile, harness version and enabled `STARLIGHTS_*`/`INTEGRATION_*`
environment-variable names. Environment values and credentials are not recorded.
Choose a different `-Profile` when changing external services, datasets or test
environment values. Full solution, filtered and opt-in SQL/browser runs must not
be treated as equivalent; existing opt-in requirements remain unchanged.

The script records the commit and a dirty-source fingerprint, and excludes runs
whose sources changed during execution from baselines. Test-count and skip
changes are visible rather than presented as performance improvements.
Regression flags require three prior per-test samples and increases exceeding
both 20% and 500ms; they are advisory. Repeat suspicious runs on an otherwise
idle machine before drawing conclusions. Summed test durations are not suite
wall time, and TRX does not separate setup/body/teardown.

Build/test/report failures return a nonzero exit code and retain available
diagnostics; failed and all-skipped runs are not successful baselines. Frontend
Node tests and the script's own reporting checks are separate:

```powershell
pwsh -File .\tools\diagnostics\tests\benchmark-tests.tests.ps1
```
