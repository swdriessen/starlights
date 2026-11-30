# Windows worktree removal can unregister before deleting files

## What happened

During authorized cleanup of clean, fully merged local worktrees, `git
worktree remove` failed on Windows with a filename-length error. Git had
already removed the worktree registration and `.git` marker, while thousands
of ignored build/cache files remained in the directory. A second removal
attempt with `core.longpaths=true` could also leave an unregistered,
non-empty directory. The cleanup had to verify the remaining contents and
process ownership before deleting only cache/generated artifacts; a separate
worktree containing unique ignored evidence was preserved.

## Impact and evidence

No branch history was rewritten, no remote ref was changed, and merged local
branches were deleted only after reachability checks. Two approved cleanup
candidates needed explicit orphan-directory verification after Git removal
partially completed. The local-005 relocation audit records the exact
worktree decisions and retained evidence.

## Candidate improvement

Before removing worktrees on Windows, inspect both ignored-file ownership and
longest paths, and identify whether deletion will include unique request data.
After any `git worktree remove` error, immediately inspect `git worktree
list`, the worktree `.git` marker, branch refs, remaining files and active
processes; do not assume the operation either fully succeeded or left the
worktree intact. Preserve unique ignored data, avoid
`git worktree remove --force`, and delete an orphan directory only when its
remaining contents are verified as disposable and the requester authorized
the cleanup.
