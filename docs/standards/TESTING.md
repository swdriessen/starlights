# Testing standard

## Contents

- [Scope and test levels](#scope-and-test-levels)
- [Unit-test design](#unit-test-design)
- [Frameworks and shared infrastructure](#frameworks-and-shared-infrastructure)
- [Browser verification](#browser-verification)
- [Execution and evidence](#execution-and-evidence)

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
- **Timely:** Write focused tests alongside the behavior they introduce or fix.
  This principle does not mandate a test-first workflow for every task.

Each unit test should verify one logical behavior with one logical assertion.
Multiple concrete assertions may establish that single outcome; keep them
together rather than splitting related facts into repetitive tests. Integration
and end-to-end journeys may span several operations and outcomes, while retaining
the isolation and automatic validation required by their test level.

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
current harness already provides those capabilities.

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

The [local test instructions](../../README.md#running-tests) own executable
commands and runner-specific project selection. For documentation-only changes,
use the [documentation validation procedure](../../.agents/skills/starlights-documentation-writer/SKILL.md#safe-migration-and-validation)
rather than application builds or tests unless an executable example changed
and requires verification.
