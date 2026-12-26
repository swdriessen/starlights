# Testing standard

## Contents

- [Scope and test levels](#scope-and-test-levels)
- [Meaningful tests](#meaningful-tests)
- [Unit-test design](#unit-test-design)
- [Frameworks and shared infrastructure](#frameworks-and-shared-infrastructure)
- [Browser verification](#browser-verification)
- [Execution and evidence](#execution-and-evidence)
  - [Cross-platform build and CI](#cross-platform-build-and-ci)

These requirements apply to new and changed code and tests. Existing deviations
are migration work, not precedent. Before the first release, also apply the
[prototyping policy](../development/PROTOTYPING.md); its scoped exceptions do
not waive current-increment safety or acceptance.

## Scope and test levels

- Use the Arrange-Act-Assert pattern in test methods. Label each present phase
  with `// arrange`, `// act` or `// assert`, using the equivalent comment
  syntax in other languages. If a phase occurs more than once in a method,
  its labels may include a short description, such as `// act - create character`
  and `// act - choose fighter class`. Otherwise, use only the phase name.
- Add focused tests for changed behavior and its important error and edge cases.
  Follow existing test and project patterns.
- Put unit tests in a test project next to the project they test, named
  `<Project>.Tests`, such as `Modules.Characters.Tests` beside
  `Modules.Characters`. Put application integration tests in
  `Starlights.Integration.Tests`, built on the harness host, base classes and
  drivers as required by the
  [integration-testing standard](./INTEGRATION-TESTING.md#shared-harness-and-prerequisites).
- Once approved Reqnroll feature files are introduced for a behavior, treat
  their scenarios as the normative acceptance source for that behavior and
  update them when its requirements change. Keep [`BEHAVIOR.md`](../specifications/BEHAVIOR.md)
  as context and an index to feature scenarios rather than a duplicate source
  of the same acceptance criteria. Until then, the existing approved
  specifications remain authoritative.
- Test behavior using real, representative content. Keep content parsing and
  validation checks distinct from user-journey acceptance; do not create an
  integration scenario for every content item.
- Use endpoint integration tests rather than endpoint unit tests.
  Domain behavior must remain testable without EF Core, a database or a DI
  container, as required by the
  [domain composition contract](../specifications/SPECIFICATION.md#domain-composition-and-ruleset-modules).
- Select checks from changed behavior, dependencies and material risks under
  [verification gates](../agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery).
  Preserve the prototype policy's distinction between useful coverage and
  repetitive tests for individual names or entries.

## Meaningful tests

- **Test-first:** For a behavior change or bug fix, write the test first
  through a public entry point and run it to confirm it fails for the expected
  reason before changing production code. Report that failure as red evidence
  in the [handoff packet](../agentic-workflow/HANDOFF.md#handoff). This does
  not apply to behavior-preserving refactors already covered by tests or to the
  [small-change exception](../agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery).
- **No tautological tests:** Every test must be able to fail for a plausible
  defect in the behavior it names. Tests that cannot are defects, not coverage.
  Do not write tests that:
  - derive expected values with the same logic or helpers as the production
    code, rather than from requirements, rules evidence or worked examples;
  - assert the value they just arranged, or a mock's configured return value;
  - verify only that mocks were called when the outcome is observable;
  - check constants, defaults, trivial accessors, exports, type hierarchies or
    language and framework behavior;
  - claim to demonstrate new or changed behavior yet still pass when the
    production change is reverted.

  A regression test for preserved behavior may pass on the base; judge it by
  whether it would catch a plausible defect, not by the red check.
- **One thing per test:** Each test verifies a single behavior, so a failure
  points to one cause. Prefer several small, focused integration tests over
  one long journey; an integration test may cover several outcomes only when
  they form one behavior that cannot be observed separately, such as save then
  reopen. Reach the starting state through driver setup or fixtures rather
  than by replaying earlier steps of the journey.
- **Clean up development tests:** Before handoff, review the tests added
  during development. Remove scaffolding, probe, characterization and
  step-by-step tests that no longer verify anything beyond the final tests,
  or refactor them into proper focused tests. Keep only tests that protect
  behavior the requester or a later change depends on.
- The verifier checks the red evidence and reverts the production change to
  confirm new behavior tests fail; see the
  [verifier](../../.github/agents/starlights-verifier.agent.md#verify-a-delivery).

## Unit-test design

Apply the F.I.R.S.T. principles to unit tests:

- **Fast:** Keep unit tests quick to run with in-memory, controlled dependencies.
  Verify real database, network and host behavior at the appropriate integration
  or end-to-end level instead.
- **Independent:** Each test owns its mutable state and can run alone or in any
  order without relying on another test's setup or outcome.
- **Repeatable:** Use deterministic inputs and control time, randomness and
  external dependencies so the same conditions produce the same result.
- **Self-validating:** Assertions determine success or failure automatically,
  with useful failure messages; logs and manual inspection are not the verdict.
- **Timely:** Write focused tests before the behavior they introduce or fix,
  as described in [meaningful tests](#meaningful-tests).

Each unit test should verify one logical behavior with one logical assertion.
Multiple concrete assertions may establish that single outcome; keep them
together rather than splitting related facts into repetitive tests. Integration
and end-to-end tests follow the [one thing per test](#meaningful-tests) rule:
they may span several operations to reach and observe one behavior, while
retaining the isolation and automatic validation required by their test level.

## Frameworks and shared infrastructure

Use MSTest, AwesomeAssertions and Moq for .NET tests. Use Reqnroll and C#
Playwright for selected end-to-end journeys.

.NET test assemblies must declare
`[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]` in their own
`MSTestSettings.cs`; referencing the integration harness does not inherit its
assembly configuration. Each test must own its mutable fixtures and storage.
Assembly-wide `DoNotParallelize` must not be used. A test class or method may
use `DoNotParallelize` only for a documented shared-state constraint that
cannot be isolated, such as process-wide telemetry or environment mutation,
or shared SQL schema migration. Use the narrowest applicable scope.

Before designing, adding, changing or reviewing integration tests, read the
[integration-testing standard](./INTEGRATION-TESTING.md). It owns mandatory
harness reuse, prerequisite improvements, reusable drivers, isolation and
event/state verification. A written requirement does not establish that the
current harness already provides those capabilities. It also owns the shared
[test budget](./INTEGRATION-TESTING.md#shared-harness-and-prerequisites) for
integration and acceptance tests.

## Browser verification

Prefer VS Code's integrated browser for running, exploring, debugging and
verifying the application. Exercise affected user journeys and inspect relevant
console/network failures rather than relying solely on builds or API calls.
Use another browser or headless tooling when necessary, and explain any
limitation. Browser checks complement automated tests.

## Execution and evidence

Test execution is not required for a change limited to non-executable comments
or whitespace, such as adding AAA labels, when it does not affect behavior,
test discovery, generated artifacts or configuration. This does not waive an
explicitly requested test or verification required for other changes.

### Cross-platform build and CI

The development CI pipeline runs on Linux
([`development-build.yml`](../../.github/workflows/development-build.yml)).
Build, restore, generation and test configuration must therefore work on
Windows and Linux.

- MSBuild targets and external commands must use cross-platform paths. Prefer
  forward slashes in project and target path strings and use MSBuild or runtime
  path APIs rather than hardcoded Windows separators.
- Literal paths passed from MSBuild to external processes must not contain a
  backslash as a path separator. This includes `Inputs`, `Outputs`, `Exec`
  arguments and generated resource paths. For example, use
  `Content/AuthoredFighter/manifest.json`, not
  `Content\AuthoredFighter\manifest.json`.
- Platform-specific shell commands and scripts must be represented explicitly
  or use a cross-platform equivalent. CI must not depend on PowerShell, CMD,
  batch syntax or Windows-only tools unless the workflow declares a Windows
  runner and the equivalent coverage is unnecessary on Linux.
- Changes to build generation or shared build infrastructure must pass the
  Linux CI solution build before delivery. A local Windows build alone is not
  sufficient evidence.

Follow [local workflow verification gates](../agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery)
for check timing, resource ownership, independent acceptance and reruns;
this standard does not introduce another full-suite gate.
Run applicable frontend build and lint scripts for frontend changes, and
report validation that cannot be run. Distinguish skipped or unexecuted
required checks from passes.

When test output is needed for analysis or requested by the user, capture it
from the focused test run. With the current .NET test runner, use
`--output Detailed --show-stdout All --show-stderr All` to include captured
output from passing tests as well as failures. In PowerShell, redirect stderr
to stdout and pipe the output to `Tee-Object` to display and save a test log.
CLI output is not necessarily formatted like a Visual Studio `.testlog`.
Agents may store the log in their session data; treat it as local, nonportable
evidence and protect any sensitive information it contains.

The [local test instructions](../reference/DEVELOPMENT.md#running-tests) own executable
commands and runner-specific project selection. For documentation-only changes,
use the [documentation validation procedure](../../.agents/skills/starlights-documentation-writer/SKILL.md#safe-migration-and-validation)
rather than application builds or tests unless an executable example changed
and requires verification.
