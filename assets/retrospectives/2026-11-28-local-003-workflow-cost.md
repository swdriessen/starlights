# local-003 workflow cost and QA rejection

## Summary

The local-003 run took roughly three hours from session start to final QA
rejection. Raw test execution was repeated, but process churn consumed more
time: specification approval reconciliation, an architecture rejection and
revision, implementation, an initial QA rejection, a repair loop, repeated
QA, and a final blocked verdict. Testing amplified the delay because no stable
snapshot was established before verification.

## Evidence

- The session began at `2026-11-28T10:11:16Z` and ended in the current QA
  rejection near `2026-11-28T13:21Z`.
- The workflow ran at least three full .NET solution test passes across
  implementation, QA, and repair re-verification:
  - initial implementation: `707` passed, `17` skipped;
  - repair report: full suite passed with `721` passed, `17` skipped;
  - final QA: full suite passed with `721` passed, `17` skipped.
- QA rejected twice before final. The first rejection found missing typed
  registration, cycle validation, exact-pin, TEST coverage, and status issues.
  The repair pass fixed the target behavior, then QA rejected again due to
  snapshot-provenance and incomplete coordination evidence.
- The standalone TEST-only host project passed independently (`2` tests), but
  it was outside `Starlights.slnx` and was not run by the standard solution
  suite or CI.
- The approval checker passed final records, but its implementation only
  recognizes an old `# Approved specification:` marker. It does not robustly
  validate architecture approval, QA approval, assignment identity, or the
  exact stage/snapshot relationships needed for delivery.

## Candidate improvements by severity

### 1. Add a gate-consistency check for complete delivery state

**Category:** Automated checks / tool economy.

The existing `tools/check-local-request-records.ps1` is a useful guardrail, but
it is not complete enough for the workflow it is supposed to protect.

Improve it to fail when:

- `status.md` and `specification.md` disagree about the effective revision;
- architecture is approved in `architecture-review.md` but `status.md` claims
  it is pending;
- implementation is reported complete while QA is not approved;
- a `qa-review.md` is rejected while status claims QA completion;
- execution ownership or a writer-stop/snapshot identifier is missing for a
  final delivery claim.

Prefer machine-readable sections or explicit keys in `status.md` so agents do
not need to infer stage from prose. Keep the script local and deterministic;
run it after every specialist handoff and before implementation/QA.

### 2. Make TEST-only coverage part of the normal solution

**Category:** Automated checks / coverage gap.

The standalone TEST-only host was a good isolation test, but omitting it from
the solution allowed it to be outside the normal suite and CI.

Add the TEST-only host project to `Starlights.slnx` and add its project to CI
or to an existing test selector. This is an environment/coverage fix, not a
new reviewer rule. It would prevent a local-only host test from being forgotten
during QA.

### 3. Add a stable-snapshot gate before QA

**Category:** Automated checks / coding standards.

The first and final QA rounds spent substantial effort establishing whether
the implementation snapshot was stable and complete. The orchestrator guidance
asks for that, but the local status record did not capture it strongly enough.

Before QA, write a snapshot record containing:

- exact source diff hash;
- changed-path list;
- implementation/repair execution IDs;
- approval-record hashes;
- an explicit writer-stop confirmation.

QA should start only if this record matches the checkout. This is a
coordination invariant, not a judgement rule. It can be checked by a script
and reviewed as a gate.

### 4. Separate targeted repair checks from the mandated final suite

**Category:** Tool economy / automated checks.

Repeated full solution test runs were expensive and did not resolve the
process defects found by QA. The implementation agent should use targeted
filters for repair, then stop. QA should own one full-suite pass on the
stable snapshot. This reduces duplicate full-suite runs unless the repair
changes a build or test surface.

The repository may still require full-suite verification twice by two
independent roles, but the workflow should make the initial implementation
run and the final QA run clearly distinct and report no extra full run merely
to reproduce a QA finding.

### 5. Make opt-in acceptance coverage explicit

**Category:** Automated checks / navigation.

The final suite reported 17 skips. The QA report distinguished browser and
ability-generation scenarios, but an agent could easily mistake a skip-heavy
suite for complete acceptance coverage.

Add a CI/reporting policy that names required opt-in suites and reports
executed versus skipped acceptance scenarios explicitly. A final delivery
command should fail or block when required scenarios are skipped, rather than
requiring a reviewer to interpret the count by hand.

## No change recommended

- Do not add a broad `CODING_STANDARDS.md` rule for this case. The defects
  were process invariants and missing test registration, both better enforced
  with scripts and solution/CI configuration.
- Do not reduce the independent architecture or QA gates. They found real
  issues and are the highest-value verification, even when the workflow was
  slow.
- Do not repeat an implementation full-suite run for every small QA correction
  unless the corrected snapshot has a fresh build or test-surface impact.

## Root cause

The primary delay was not one large test run. It was unstable workflow state:
approval and stage records drifted, implementation authorization was not
represented clearly, repairs did not have a stable integrated snapshot, and
QA had to reconstruct provenance before it could review code. Existing test
coverage was adequate for the targeted repaired defects, but it was split
between the solution and a standalone host project, and required browser
acceptance work remained opt-in.
