# Repository Diagnostics

## Contents

- [Test timing benchmarks](#test-timing-benchmarks)
  - [Final .NET QA](#final-net-qa)
- [DND5E5 build projection benchmarks](#dnd5e5-build-projection-benchmarks)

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

Defaults are `-Configuration Debug`, `-Profile default` and the test runner's
module parallelism. The script omits `--max-parallel-test-modules` unless
`-MaxParallelTestModules` is explicitly supplied for a diagnostic run.
History records omitted parallelism as `default`, separately from numeric
overrides. Module parallelism does not override parallelization within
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
diagnostics; failed and all-skipped runs are not successful baselines. The
[frontend workspace tests](../../docs/reference/DEVELOPMENT.md#frontend-tests) are a separate final
QA requirement and are not run by this script. The script's own reporting checks
are also separate:

```powershell
pwsh -File .\tools\diagnostics\tests\benchmark-tests.tests.ps1
```

### Final .NET QA

Use the [final .NET QA command](../../docs/reference/DEVELOPMENT.md#final-net-qa) for a Release
solution build and full .NET suite with retained logs, TRX and timing reports.
This uses the runner's default module parallelism and preserves existing
SQL/browser opt-ins. It is not a reduced acceptance suite or a runtime limit:
a slow individual module can still dominate the total run.
Parallel frontend tests can affect timings; do not use runs with competing
checks as performance baselines.

## DND5E5 build projection benchmarks

The opt-in BenchmarkDotNet harness prepares Fighter compositions using the
pinned F05 1.3.0 content and public Character domain operations, then measures
`BuildRules.View` for level 1, level 4, and an armed level-20 build. Fixture
construction is outside the timed methods; the measurements exclude HTTP,
database, host startup, and test cleanup. This provides a comparable
Ruleset-projection baseline, not a replacement for the integration test.

Run the complete benchmark from the repository root:

```powershell
dotnet run --project .\tools\benchmarks\Starlights.DND5E5.BuildBenchmarks\Starlights.DND5E5.BuildBenchmarks.csproj `
  --configuration Release -- --filter "*FighterBuildRulesBenchmarks*" --job Short --join
```

For a quick discovery and execution smoke check, add `--job Dry` after the
filter instead of `--job Short --join`. ShortRun uses three measured iterations;
use BenchmarkDotNet's default job when a more stable estimate is needed.
BenchmarkDotNet reports timing and allocations; its environment and content
state should be recorded with results when comparing refactors.
Generated reports are written under the Git-ignored `BenchmarkDotNet.Artifacts/`.

For before/after comparisons, keep the same fixture, runtime, configuration
and job, and run sequentially without competing builds or tests. Pass a distinct
`--artifacts` directory for each run, such as
`--artifacts artifacts\build-performance\before`, to preserve the reports.
Compare each method with its own earlier result: the report's `Ratio` column
compares against the level-1 method in that run, not against an earlier revision.
`Allocated` is cumulative managed allocation per projection, not retained heap
size. A faster individual projection does not establish an equal speedup for
the complete integration journey; rerun that journey separately.
