# Benchmark and contract evidence before performance claims

## What happened and impact

Integration optimization removed an unavailable telemetry-exporter disposal
delay and reduced repeated computation while preserving the original journeys.
One matched run of the same 49 passing Debug cases improved from a mean of
11.618267 seconds to 6.840847 seconds, with seven skips in both runs. This was
1.698 times faster, not the requested 20 times. A later repaired-snapshot run
averaged 15.219685 seconds for the same cases and skips. The earlier improvement
was not reproduced; the cause of the variation is unknown. Neither run meets
the exact requested threshold.

Independent full QA also found a reflection caller outside the initially
selected ruleset test project that still expected the original three-argument
private `EvaluateCore` method. The reflection contract was restored rather than
weakening that test. An additive harness API design review was obtained late;
its first review identified missing middleware and driver-transport boundaries.

## Evidence and analysis

- The retained benchmark reports are local, nonportable session evidence:
  `baseline-suite`, `comparison-final` and `repaired-comparison` TRX files. Passing-case counts,
  configuration and skips match; expanded migration or Release-suite timings
  are not interchangeable with this baseline.
- [The reflection caller](../../src/modules/characters/Modules.Characters.Tests/Characters/BuildEvaluationTests.cs)
  exercises duplicate-occurrence retry behavior through the private method.
  A green owning-project suite did not cover this dependent caller.
- [The architecture standard](../../docs/standards/ARCHITECTURE.md#independent-architecture-review)
  already requires proportional review before shared-contract changes.
  Missing that gate was execution friction, not missing policy.
- The initial full-QA verdict reported 1,244 passes, one reflection failure and
  64 skips. These are historical findings, not final repaired-snapshot results.
- Different-vendor reviewer selection could not be confirmed because runtime
  model identity and selection were unavailable. Separate fresh execution and
  paused writers supplied independence; the limitation was reported.

## Candidate improvements

### Preserve comparable workload and exact thresholds

- **Proposal:** Keep the existing benchmark workload, passing-case denominator,
  configuration and skip count fixed when checking a multiplier target.
- **Rationale:** A faster individual request or newly expanded test suite is not
  evidence that the requested average multiplier was reached.
- **Verification:** Calculate the passing-test mean from matched TRX reports and
  compare it directly with the baseline divided by the requested multiplier.
- **Outcome:** Already applied to this task; the target remains unmet and the
  measured overall improvement is not repeatable.
- **Outcome evidence:** The matched 49-case comparison and failed threshold
  check described above.

### Search non-C# binding contracts before signature edits

- **Proposal:** Include reflection names and invocation argument counts when
  selecting dependent checks for a computation refactor.
- **Rationale:** Reflection consumers can compile while an altered private
  signature breaks at runtime.
- **Verification:** Run the existing duplicate-retry test after restoring the
  three-argument entry point, then complete independent full QA.
- **Outcome:** Repair applied; full repaired-snapshot QA remains a separate gate.
- **Outcome evidence:** All 23 `BuildEvaluationTests` passed after the repair.

### Apply the existing architecture gate at the first shared seam

- **Proposal:** Before implementation, include middleware lifetime/failure
  isolation and ordinary versus raw driver transport in the proportional
  shared-harness proposal.
- **Rationale:** These boundaries were absent from the first late design review.
- **Verification:** Obtain an independent verdict on the complete proposal,
  then compare the delivered public and registration boundaries with it.
- **Outcome:** Corrective proposal approved; no workflow-policy change applied.
- **Outcome evidence:** Fresh H2 review approved the two missing boundaries and
  reported the runtime model-selection limitation.
