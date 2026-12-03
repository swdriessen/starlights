# Unrelated branch consolidation

## What happened and impact

After US02 acceptance, the coordinator interpreted a request to consolidate
branches and reclaim disk space as covering old branches unrelated to US02.
Seven old branch tips, dated August 2025 through May 2026, were merged or
reconciled into the local integration branch and their local refs deleted.
Three merges changed only history; the others also changed files. Deleting refs
did not itself reclaim worktree disk space. The requester stopped this work
and clarified that unrelated branches require explicit authorization.

The seven branch refs and their tracking settings were restored at their
original tips. With separate requester approval, the unwanted merges were
removed from the local integration history. The requester's later workflow
commit was recreated with its contents and metadata preserved, changing its
ID from `204a063` to `90842c5`. The unrelated board modification was
preserved. Nothing was pushed.

## Evidence and analysis

- The local reflog records merges `1906346`, `9b1446b`, `4eab0a4`,
  `cdeaddd`, `b92f130`, `3b47adc` and `3ac544b`, followed by the
  restoration to `90842c5`. Git ancestry checks after recovery showed that
  none of the seven old branch tips remained an ancestor of integration.
- The requester explicitly distinguished current work from old branches.
  The coordinator failed to establish that boundary before assignment;
  passing the expanded scope to a worker did not authorize it.
- The security impact of the old material is unknown; it was not assessed as
  a vulnerability review. History-only reconciliation did not import its
  files but did add the old commits to the integration history.

## Candidate improvements

### BRANCH-01 Scope before consolidation

- **Proposal:** Require the coordinator to identify current-request branches
  and obtain explicit authorization identifying unrelated branches before
  merging or deleting them, including history-only merges.
- **Rationale:** A broad cleanup instruction did not establish ownership or
  make old experiments part of US02.
- **Verification:** Check that a current-task branch can be assigned, while an
  unrelated old branch and a history-only merge require explicit selection.
- **Outcome:** Applied in [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#branch-scope).
- **Outcome evidence:** The guidance assigns the boundary to the coordinator
  and distinguishes reference cleanup from disk-artifact cleanup.
