# Private data in SQL Server errors hidden by SQLite tests

## What happened and impact

The self-service account delivery required that email addresses are never
logged. Its integration tests passed, but independent verification on SQL Server
found addresses in error logs. Repairing that, the implementer found the same
text in traces. The delivery needed a second verification round.

## Evidence and analysis

- SQL Server quotes the conflicting value in unique-index errors
  ("The duplicate key value is (...)"). SQLite names only the column. The shared
  harness uses SQLite, so no integration test could expose the leak.
- Entity Framework Core logged the message before application code could catch the
  exception. The installed OpenTelemetry instrumentation also copied it into the
  span status, while the current upstream source does not. Reading upstream
  source gave the wrong answer; exporting real spans gave the right one.
- The implementer's first live probe printed nothing because its error output was
  suppressed. The scan then reported zero addresses although no request had been
  sent. Checking for the expected conflicts exposed this.
- The [Identity privacy test](../../src/tests/integration/Starlights.Integration.Tests/Identity/Accounts/AccountPrivacyTests.cs)
  now reproduces SQL Server's message with a SQLite trigger.

## Candidate improvements

### 1. Check provider error text when private values are constrained

- **Proposal:** In the integration-testing standard, require a check of logs and
  traces for a rejected write when a change adds a unique index or constraint on
  private data. Allow a SQLite trigger that reproduces SQL Server's message.
- **Rationale:** The standard already asks for SQL Server checks of
  provider-specific constraints, but does not mention what their errors disclose.
- **Verification:** Remove the Identity sanitizing and confirm that the check fails.
- **Outcome:** Pending; not authorized or applied.

### 2. Require positive evidence in absence checks

- **Proposal:** When a check claims that something is absent from output, also
  record that the triggering event occurred, such as the number of failed
  commands, and do not suppress the probe's error output.
- **Rationale:** An empty result from a probe that never ran looks like a pass.
- **Verification:** Run the probe against a stopped application and confirm that it
  reports a failure.
- **Outcome:** Pending; not authorized or applied.
