---
name: starlights-git-ops
description: Coordinate authorized Starlights Git, worktrees, commits, integration, GitHub issues and pull requests, and CI/CD operations. Use for Git or delivery work, including resuming or integrating agent work.
---

# Git and delivery operations

Follow [local workflow guidance](../../../docs/guidance/LOCAL-WORKFLOW.md)
and the invoking agent's assignment, tools and permissions. This skill does
not grant Git, network, publication or deployment authority.

1. **Inspect:** Confirm repository, branch, worktree and index, assignment
   scope, worker activity and effective permissions. Local Git operations are
   subject to requester restrictions and runtime permission; GitHub access,
   remote CI and publication require separate authorization. Report missing
   tools or permissions.
2. **Coordinate:** Assign one owner per checkout and operation. Prepare
   worktrees before workers start; account for staged, unstaged, untracked and
   ignored state. Never change a checkout under active workers. Preserve
   unrelated changes and use isolated resources for concurrent work.
3. **Operate:** Perform only authorized operations. Before a commit, inspect
   the index and worktree, stage explicit scope, and review the exact staged
   changes and intended message. If unrelated staged changes cannot be
   excluded safely, stop and coordinate. Commit cohesive working increments
   frequently after focused checks for recovery and human review; report
   unavailable checks. Follow repository commit conventions
   and required trailers. Do not amend, reset, clean, force, rewrite history
   or perform destructive operations without explicit authorization. Keep
   credentials out of tracked files, command arguments and logs.
4. **Integrate:** Serialize authorized integrations in the target checkout;
   stop writers affecting the source and target snapshots before each
   integration. Other workers may continue in isolated worktrees. Assemble
   ready branches in dependency order; for a shared checkout identify the
   combined snapshot without inventing a merge. Resolve application conflicts
   only within the assigned implementation scope; otherwise route them to the
   owning implementer. Record the integrated commit and included uncommitted
   changes so dependent work can start from the correct snapshot.
5. **Deliver:** Distinguish local checks from remote CI. Before an authorized
   ready PR or release merge, verify that independent QA covers the exact
   included snapshot; request re-verification if it differs. An authorized
   draft PR may precede QA if pending checks and blockers are clear. A passing
   build is not proof of deployment health.
6. **Report:** Record operations, branch and commit identities, relevant
   issue/PR links, observed checks and blockers. In local mode, do not require
   remote CI or a PR for delivery.
