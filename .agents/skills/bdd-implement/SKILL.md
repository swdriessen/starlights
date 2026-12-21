---
name: bdd-implement
description: Automate the scenarios of an existing acceptance feature file with Reqnroll bindings, drivers and hooks on the integration host; production code changes only when explicitly allowed.
argument-hint: <existing .feature file to implement>
disable-model-invocation: true
---

# BDD implementation

Make the scenarios of one feature file in
`src/tests/acceptance/Integration.Acceptance.Tests/Features/` executable. The
feature file is the acceptance contract: the bindings adapt to its wording, and
the application behavior it describes is what the scenarios prove.

## Boundaries

- **Feature file is read-only.** Steps, wording, tables, ordering and
  formatting stay exactly as written. The only permitted edit is a lifecycle
  tag on an in-scope scenario, as described under
  [classify each scenario](#5-classify-each-scenario). If a step seems wrong,
  ambiguous or untestable, stop and ask; changes of meaning go back to
  `/bdd-discover` or `/bdd-formulate`.
- **Test code only, by default.** Edit only the acceptance project and the
  `src/tests/integration/drivers/Integration.Drivers.*` projects. Leave
  production code under `src/` unchanged, which keeps the implementation
  small. When a scenario needs behavior the application does not have, the
  scenario is blocked: report it and let the requester decide whether to
  implement that behavior.
- **Production code needs explicit permission.** Implement missing
  application behavior only when the requester explicitly allows production
  changes, for the scenarios they name. Then implement only what those
  scenarios need, test-first against their red runs, following the
  [C# standard](../../../docs/standards/CSHARP.md) and the
  [architecture standard](../../../docs/standards/ARCHITECTURE.md) and its
  review gates. A blocked scenario or a general request to implement a
  feature file is not that permission.
- **Harness contract changes need approval.** Changing
  `Starlights.Integration.Harness` is a shared-contract change under the
  [architecture review gate](../../../docs/standards/ARCHITECTURE.md#independent-architecture-review).
  Stop and ask before making one.

## Before writing

Read the [integration-testing standard](../../../docs/standards/INTEGRATION-TESTING.md),
the [testing standard](../../../docs/standards/TESTING.md) and the
[BDD writing standard](../../../docs/standards/BDD-STYLE.md). Then read the
existing automation, because most steps should reuse it:

| Layer | Location | Role |
| --- | --- | --- |
| Step definitions | `Integration.Acceptance.Tests/StepDefinitions/` | `[Binding]` classes that translate one step into driver calls and assertions. Bindings are global across classes. |
| Scenario session | `Integration.Acceptance.Tests/ScenarioSessionContext.cs` | Signed-in session, client and event listener of one scenario. |
| Hooks | `Integration.Acceptance.Tests/Hooks/IntegrationHostBuilderHooks.cs` | Builds one isolated `IntegrationHost` per scenario, registers drivers with `WithDriver<T>()` and puts `IIntegrationHost` and the session context in the scenario container; disposes them afterward. |
| Drivers | `src/tests/integration/drivers/Integration.Drivers.*` | `IDriver` classes that own application operations through real HTTP/application boundaries. |
| Driver context | `IDriverContext` classes beside their drivers | Host-scoped, therefore scenario-scoped, state shared by drivers, such as the last created Character. |
| Host | `Starlights.Integration.Harness` | `IIntegrationHost`, `Host.GetDriver<T>()`, storage, authentication, browser writes and event observation. |

## Workflow

### 1. Fix the scope

List every scenario with its tags. The in-scope scenarios are those the
requester names, or otherwise every scenario in the file except `@backlog`
scenarios. A scenario tagged `@ignore` is in scope when it is not `@backlog`:
implementing it is what lifts the tag.

Done when every scenario in the file is marked in scope or out of scope.

### 2. Map steps to bindings

Build the project and run the in-scope scenarios; Reqnroll reports each
unbound step with a skeleton. For every in-scope step, record one of:

- **Reuse:** an existing binding matches the wording *and* the meaning. A
  regex that matches text but does something else is not a reuse.
- **New binding:** no binding matches. Put it in the step-definition class for
  its domain area, or a new `<Area>StepDefinitions` class.
- **Conflict:** the step matches several bindings, or reusing one would change
  its meaning for another feature. Resolve with a more specific regex, never by
  rewording the step.

Done when every in-scope step has exactly one intended binding.

### 3. Write the bindings test-first

Write all bindings before extending drivers, then run the scenarios and confirm
they fail for the expected reason. That failure is the *red* evidence.

- Inject `IIntegrationHost` and `ScenarioSessionContext` through the
  constructor and get drivers with `Host.GetDriver<T>()`. Keep host building in
  the hooks.
- **Given** reaches the starting state through drivers or preset fixtures; it
  verifies a precondition that it cannot establish.
- **When** performs exactly the one business action through a driver.
- **Then** reads back through a public query and asserts the observable
  outcome with AwesomeAssertions and a `because` message. Use expected values
  from the feature file, not the production calculation as its own oracle.
- Bind each step to executable automation. `WriteStepNotImplemented` and
  `ThrowStepNotImplemented` are not implementations of in-scope steps.
- Pass the intended client explicitly; a remembered Character ID does not
  select an owner session.

### 4. Extend drivers and hooks

When an operation is missing, add or extend a driver in the matching
`Integration.Drivers.*` project rather than calling HTTP from a binding.
Follow [reusable user journeys](../../../docs/standards/INTEGRATION-TESTING.md#reusable-user-journeys)
for happy-path versus raw operations, explicit-ID overloads and driver
context, and [event-based verification](../../../docs/standards/INTEGRATION-TESTING.md#event-based-verification)
when the operation has an event contract.

- Store state shared across steps or drivers in an `IDriverContext`; put
  scenario-only test state, such as sessions, in `ScenarioSessionContext`.
- Register a new driver in `IntegrationHostBuilderHooks` with
  `WithDriver<T>()`, which also registers the contexts its constructor needs,
  and add a project reference for a new driver project.

Done when every in-scope step runs automation through a driver and no binding
builds a host, `HttpClient` or service provider.

### 5. Classify each scenario

Run the in-scope scenarios; for selection and filter syntax, use the
`run-tests` skill. Feature and scenario tags become MSTest test categories.
Classify each scenario as:

- **Green:** it passes. Remove `@ignore` and `@blocked` from the scenario if
  present.
- **Automation defect:** it fails because of a binding or driver. Fix it and
  rerun.
- **Blocked:** it fails because the application lacks the behavior or behaves
  differently from the scenario, and production changes are not explicitly
  allowed for it. Keep the full bindings and add `@ignore @blocked` to the
  scenario if not already present, in the tag order of the
  [BDD writing standard](../../../docs/standards/BDD-STYLE.md#tags). Record the
  failure message as evidence. With explicit permission, implement the
  behavior instead and rerun until the scenario is green.

Make assertions pass by fixing automation, never by weakening the assertion,
skipping a step or replacing required application behavior with a test double.
Test doubles may control external dependencies or inject failures only.

Done when every in-scope scenario is green or blocked, and the whole project
still builds and runs.

### 6. Report

Report one row per in-scope scenario:

| Scenario | Tags | Result | Evidence |
| --- | --- | --- | --- |
| `<scenario name>` | `@ignore @blocked` | green, blocked or out of scope | red failure, final run, blocker |

Also list new or reused bindings, driver, context and hook changes, any
permitted production changes, every feature-file tag change, and checks that
were not executed. For each blocked
scenario, state the missing or differing application behavior so the requester
can decide on a production change.
