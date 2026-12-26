# Scout topic playbook

Each section lists the scan evidence, the judgment checks that extend it, the
skills to load for a fix, the deterministic verification, and boundaries.
"Kinds" are `kind` values in `scan.json`. Paths are relative to the checkout.
Skills marked *(optional)* are not part of this repository; use them when
installed, otherwise apply the cited standard directly.

Auto-mode priority order: build-warnings, dead-code, agent-workflow-docs,
documentation, obsolete-tests, slow-tests, frontend-lint, code-quality,
test-coverage-gaps, performance, dependency-hygiene.

## Contents

- [Shared verification](#shared-verification)
- [build-warnings](#build-warnings)
- [dead-code](#dead-code)
- [agent-workflow-docs](#agent-workflow-docs)
- [documentation](#documentation)
- [obsolete-tests](#obsolete-tests)
- [slow-tests](#slow-tests)
- [frontend-lint](#frontend-lint)
- [code-quality](#code-quality)
- [test-coverage-gaps](#test-coverage-gaps)
- [performance](#performance)
- [dependency-hygiene](#dependency-hygiene)

## Shared verification

- **Static topics:** rerun `dotnet starlights scan --no-tests` and compare
  `scan.json` with the baseline scan: the targeted signal is gone or smaller and
  no topic gained signals.
- **Code changes:** build the affected projects and run focused tests with the
  [run-tests](../../run-tests/SKILL.md) skill.
- **Timing claims:** use the
  [test timing benchmarks](../../../../tools/diagnostics/README.md#test-timing-benchmarks)
  with the same `-Project`/`-Filter` before and after, three runs each on an
  otherwise idle machine. Compare medians; an improvement counts when it
  exceeds both 20% and 500 ms, mirroring the script's regression rule.

## build-warnings

- **Evidence:** `warning-<code>` signals, grouped by code and project, from a
  non-incremental build.
- **Judgment:** Prefer codes with many occurrences in one project and codes the
  [C# standard](../../../../docs/standards/CSHARP.md) or `.editorconfig` treat
  as errors elsewhere.
- **Fix with:** `csharp-refactoring` for renames such as `IDE0130` namespace
  moves; add `dotnet-breaking-changes` when a public or `InternalsVisibleTo`
  surface changes; `msbuild` for `NU`/MSBuild warnings.
- **Verify:** `dotnet build <project> --no-incremental -tl:off` shows zero
  occurrences of the code, plus shared verification.
- **Boundaries:** Do not suppress a warning to make it disappear unless the
  suppression is the documented fix and is justified in the commit.

## dead-code

- **Evidence:** `obsolete-member`, `warning-CS0618`/`CS0612` (obsolete use),
  unused-member warnings (`IDE0051`, `IDE0052`, `CS0169`, ...).
- **Judgment:** Count references with code search before removing; include
  reflection, serialization, DI registration and configuration names.
- **Fix with:** `csharp-refactoring`; `aspire` *(optional)* sub-skills for Aspire API
  migrations such as `AddProject` to `AddDotnetProject`.
- **Verify:** zero references remain, build has no new warnings, focused tests
  pass, plus shared verification.
- **Boundaries:** Public or cross-assembly removals need
  `dotnet-breaking-changes`; obsolete members with a migration message are
  candidates only when every caller can move in the same change.

## agent-workflow-docs

- **Evidence:** `broken-link` signals under `.agents/`, `.github/`,
  `docs/agentic-workflow/` and `AGENTS.md`.
- **Judgment:** Retrospectives in `assets/retrospectives/` whose lessons are
  unprocessed; skill or agent instructions that name missing skills, commands
  or paths; duplicated rules across skills.
- **Fix with:** `starlights-documentation-writer` and `writing-for-agents` *(optional)*;
  `starlights-workflow-improvement` for processing lessons, which needs
  authorization to apply.
- **Verify:** shared verification shows the link signals gone; cited commands
  and paths exist.
- **Boundaries:** Historical records keep their observations; repair links
  only.

## documentation

- **Evidence:** `broken-link` signals elsewhere in the repository.
- **Judgment:** For files in `recent-churn`, find documents that reference
  them (search for the path, type or command) and check that the described
  behavior, commands and options still match the code. Check TOC and heading
  rules from the documentation skill.
- **Fix with:** `starlights-documentation-writer`.
- **Verify:** shared verification; every corrected claim cites the code line
  that supports it.
- **Boundaries:** Specifications describe approved targets; a mismatch with
  current code is reported as **needs decision**, not rewritten to match code.

## obsolete-tests

- **Evidence:** `skipped-test` (not executed in the benchmark run) and
  `disabled-test` (`[Ignore]`, `Assert.Inconclusive`, `it.skip`, ...).
- **Judgment:** Distinguish opt-in gates (environment-variable SQL/browser
  suites) from retired tests; find tests that only cover removed behavior or
  duplicate a newer test.
- **Fix with:** `starlights-maintenance`, `writing-mstest-tests`.
- **Verify:** the disabled-test signal is gone, the test count change is
  explained per removed test, and the remaining suite for the module passes.
- **Boundaries:** Opt-in gates are not obsolete. Retired tests marked
  `Do not enable without explicit permission` are **needs decision** for both
  enabling and deletion.

## slow-tests

- **Evidence:** `slow-test` (seconds per test) and the benchmark
  `summary.md` regressions.
- **Judgment:** Look for repeated host or fixture startup, sleeps and polling,
  redundant setup per test, and serialized work that the
  [testing standard](../../../../docs/standards/TESTING.md) allows to run in
  parallel. Read the
  [integration-testing standard](../../../../docs/standards/INTEGRATION-TESTING.md)
  before touching integration tests.
- **Fix with:** `starlights-maintenance`, `writing-mstest-tests`.
- **Verify:** the timing rule in [shared verification](#shared-verification);
  assertions and isolation unchanged.
- **Boundaries:** Do not weaken what a test proves to make it faster.

## frontend-lint

- **Evidence:** `lint-rule` signals from oxlint (`src/frontend`).
- **Judgment:** Apply the [frontend standard](../../../../docs/standards/FRONTEND.md)
  to components in `recent-churn`.
- **Fix with:** the frontend standard; `shadcn` for component work.
- **Verify:** `npm run lint` and `npm run build` in `src/frontend` pass and the
  rule count drops.

## code-quality

- **Evidence:** `large-file` (lines), `work-marker` (TODO/FIXME/HACK) and
  `recent-churn` (commits in the scan window).
- **Judgment:** For high-churn files, review recent diffs with
  `git log -p --since=<days>.days -- <file>` against the
  [C# standard](../../../../docs/standards/CSHARP.md) or frontend standard and
  cite each violated rule. For large files, name the separate responsibilities
  before proposing a split.
- **Fix with:** `starlights-refactor-readability`, `csharp-refactoring`,
  `codebase-design` *(optional)* for module seams.
- **Verify:** focused tests pass unchanged; the cited rule violation is gone;
  for splits, the original file's `large-file` metric drops.
- **Boundaries:** Behavior-preserving only; contract or module-boundary
  changes follow the architecture gate in `AGENTS.md`.

## test-coverage-gaps

- **Evidence:** `changed-without-tests` (production C# changed in the window
  with no change to its test projects) and `no-test-project`.
- **Judgment:** Read the diffs and name the behavior that lacks a test.
  Before claiming a gap for `no-test-project`, search integration and
  module-level suites for the project's types.
- **Fix with:** `tdd` *(optional)*, `writing-mstest-tests`; integration tests follow the
  integration-testing standard.
- **Verify:** the new test passes, and goes red when the covered behavior is
  temporarily broken; revert the break before committing.
- **Boundaries:** Tests document current approved behavior; a test that would
  pin suspect behavior is **needs decision**.

## performance

- **Evidence:** `slow-test-module`, benchmark regressions, and the
  [build projection benchmarks](../../../../tools/diagnostics/README.md#dnd5e5-build-projection-benchmarks).
- **Judgment:** Inspect data access in `recent-churn` files with
  `optimizing-ef-core-queries`; use `aspire-monitoring` *(optional)* traces when a running
  environment is available.
- **Verify:** a before/after measurement with the same harness and settings,
  reported with both numbers.
- **Boundaries:** No claim without a measurement.

## dependency-hygiene

- **Evidence:** `vulnerable-package` (metric is severity: 4 critical to 1 low),
  `outdated-package`, `outdated-npm-package`, `NU` warnings. Requires
  `--dependencies`.
- **Judgment:** Rank vulnerabilities first, then packages pinned in
  `Directory.Packages.props` across many projects; read release notes for
  major versions.
- **Fix with:** `msbuild` for central package management issues.
- **Verify:** the full-tier checks in
  [verification tiers](../../../../docs/agentic-workflow/LOCAL-WORKFLOW.md#verification-tiers),
  then a rerun with `--dependencies` shows the package resolved.
- **Boundaries:** Dependency updates are full tier; major versions are
  **needs decision** in auto mode.
