---
name: starlights-maintenance
description: 'Make one small, behavior-preserving improvement to Starlights tests or test helpers. Use for targeted test cleanup or a short autonomous maintenance/refactoring cycle.'
---

# One maintenance fix

Follow [repository instructions](../../../AGENTS.md) and
[local workflow guidance](../../../docs/guidance/LOCAL-WORKFLOW.md).
Work directly; use independent review where repository guidance requires it.

1. **Focus:** Use the supplied issue, test, file or folder. Otherwise choose one
   concrete issue in the recently discussed test code. With no usable context,
   ask for a target instead of scanning the whole repository.
2. **Choose:** Identify one worthwhile, bounded improvement: duplicated logic,
   tangled responsibilities, unnecessary work, confusing structure or fragile
   setup. State the problem and intended benefit briefly, then proceed without
   routine approval. A code-quality improvement does not require timing data.
3. **Fix:** Make the smallest coherent change to tests, fixtures or test helpers.
   Preserve assertions, test intent, isolation and the integration boundary being
   exercised. Reuse existing helpers and load applicable refactoring/test skills.
   If the fix requires production behavior, contract or security-policy changes,
   stop and report that boundary rather than expanding scope.
4. **Verify:** Run focused checks covering the change and satisfy applicable
   repository verification/review gates. Repair failures caused by the change;
   stop on an unresolved blocker. Measure before/after when claiming a performance
   improvement, not for every structural cleanup.
5. **Stop:** Report what changed, why it is better and the actual check results.
   Finish after this one improvement; do not start a backlog or another cycle.
   Leave changes unstaged and uncommitted unless explicitly authorized otherwise.
