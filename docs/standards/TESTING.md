# Testing standard

## Contents

- [Scope and test levels](#scope-and-test-levels)
- [Frameworks and shared infrastructure](#frameworks-and-shared-infrastructure)
- [Browser verification](#browser-verification)
- [Execution and evidence](#execution-and-evidence)

These requirements apply to new and changed code and tests. Existing deviations
are migration work, not precedent. Before the first release, also apply the
[prototyping policy](../development/PROTOTYPING.md); its scoped exceptions do
not waive current-increment safety or acceptance.

## Scope and test levels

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

## Frameworks and shared infrastructure

Use MSTest, AwesomeAssertions and Moq for .NET tests. Use Reqnroll and C#
Playwright for selected end-to-end journeys.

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

Follow [local workflow verification gates](../agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery)
for check timing, resource ownership, independent acceptance and reruns;
this standard does not introduce another full-suite gate.
Run applicable frontend build and lint scripts for frontend changes, and
report validation that cannot be run. Distinguish skipped or unexecuted
required checks from passes.

The [local test instructions](../../README.md#running-tests) own executable
commands and runner-specific project selection. For documentation-only changes,
use the [documentation validation procedure](../../.agents/skills/starlights-documentation-writer/SKILL.md#safe-migration-and-validation)
rather than application builds or tests unless an executable example changed
and requires verification.
