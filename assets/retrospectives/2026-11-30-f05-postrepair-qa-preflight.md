u# F05 post-repair QA preflight

## What happened

After the T12 fallback repair (`91494f7`) received an independent source-review
approval, the focused QA assignment stopped before running tests. It reported
that the approval record was not available in its isolated worktree and that
an active Visual Studio VSTest process and MSBuild node had unclear ownership.
It correctly left those processes untouched.

## Impact

The repair remains unmerged and has no independent post-repair QA. US01
acceptance and US02 remain blocked. The implementer's focused build, mastery
tests (13/13) and T04 regression (16/16), and the independent source-review
approval remain useful bounded evidence, not QA acceptance.

## Evidence and cause

The QA report is retained at
`.agent-work/local-005/US01/evidence/t12-postreview-qa-91494/report.md`.
The approval record was saved in the main checkout's ignored request records,
while QA ran in a separate worktree; the record was not made available at the
path QA inspected. Process ownership was not established, so safe test
execution could not be confirmed. No test failure or product defect was
established.

## Candidate improvements

- Before dispatching QA into a separate worktree, make its required approval,
  specification and prior-evidence records available there, or include their
  relevant findings and hashes directly in the assignment.
- Reconcile active test/build processes and their ownership immediately before
  QA starts. Do not start a competing test run or terminate an unowned process;
  pause and request owner clarification when ownership remains ambiguous.
- Make the QA handoff checklist record the exact tested commit, accessible
  approval evidence, process/resource owner, and isolated output path before
  the first command runs.
