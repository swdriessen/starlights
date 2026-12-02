# US02 worktree and review cost

## What happened and impact

F05-US02 accumulated separate worktrees for sequential implementation tasks,
repairs and a baseline diagnosis. On 2026-12-01 at 23:04 +01:00, the local
inventory recorded 18 registered worktrees, including the integration
checkout, with approximately 51.28 GiB of logical file length. This is not a
measurement of physical allocation. The final review artifacts added another
5.04 GiB of logical file length. Two worktrees had tracked modifications;
ignored and untracked data also require inspection before removal.

The agents also created `F:\Starlights-artifacts` outside the repository. On
inspection it contained eight US02 directories totaling approximately
24.17 GiB of logical file length, including the final-review artifacts above.
One directory contains the baseline diagnostic worktree, so its approximately
2.35 GiB is also included in the worktree total; do not add the two totals
without adjusting for this overlap. Logical length is not physical allocation.
The directories contain isolated .NET builds, test results and caches, browser
tooling and temporary review files, and a baseline source checkout.

The final US02 review completed but did not accept the story: the full .NET
suite failed with 1,144 passed, 12 failed and 30 skipped. Build, frontend,
browser and focused SQL checks passed. The nine FighterChoice failures passed
in the pre-US02 baseline; the two registration timeouts were also present
there. The F04 migration-harness issue is tracked separately. The elapsed
workflow did not yield an accepted US02 increment.

## Evidence and contributing factors

- The session log shows the US02 orchestrator creating 12 task-specific
  worktrees between 07:14 and 09:52 UTC, including separate repair and
  frontend-retry checkouts. A later baseline diagnostic created another, and
  the resumed orchestrator created a SQL-matrix worktree at 19:26 UTC. Those
  checkouts appear in the final inventory. This contradicts the resumed
  orchestrator's report that it created no worktrees; it had created the
  SQL-matrix worktree before the requester reiterated the reuse instruction.
  The inventory and session log do not establish ownership or safe removal for
  every older checkout.
- Existing local workflow guidance already favors the existing checkout for
  simple work and final review, and separate worktrees when parallelism
  benefits. The recorded plan nevertheless assigned sequential slices to fresh
  worktrees without a documented reuse or retirement decision. The log shows
  creation; it does not prove a specific underlying model or policy defect.
- The session log shows C: running low on free space before final QA. At
  10:29 UTC the orchestrator created an F: review directory and installed
  isolated browser tooling there; the reviewer subsequently put .NET build
  outputs, package caches and test results there. Later US02 executions
  continued using separate F: directories, including after the requester
  reported that disk space was available again. Isolating outputs reduced
  conflicts and avoided C: pressure, but duplicated large outputs and shifted
  storage use to another drive. The log does not show the requester explicitly
  selecting F:; the drive choice and its expected footprint were not clearly
  surfaced to them. The requester’s later note that space was available was
  not an instruction to use F:.
- The examined session log records 4,080 tool starts across the conversation
  and its agents, including 1,863 file views, 897 PowerShell calls and 574
  searches. The resumed orchestrator itself had 299 recorded calls, including
  121 views, 80 PowerShell calls and 49 searches. The runtime's reported 727
  is not directly comparable to that per-agent count; its aggregation method
  is not established. Call count alone does not measure cost or usefulness.
- Two independent US02 review assignments lasted approximately 72 and 121
  minutes, measured from task start to return. They covered more than browser
  work; the second followed repairs and required another stable-snapshot
  review. The log also shows a preflight-only attempt before the first
  assignment. These overlapping task durations must not be added to child
  tool durations as if they were independent wall-clock time.
- The two later reviewers made 108 integrated Playwright tool calls in total,
  with six calls reported as failures. Logged examples include an ambiguous
  locator, selecting a non-select control, a browser protocol error, and
  script errors. No explicit Playwright timeout was found in those call
  results; one failed call had no result text, and earlier command-line browser
  checks or missing traces may have different outcomes. A `timeout` parameter
  in an invocation is not evidence that the invocation timed out. Tool call
  durations total about 226 seconds, excluding time between calls and other
  browser-related commands. Neither reviewed execution was the orchestrator:
  the log attributes these calls to independent reviewer agents. The earlier
  concern about orchestrator-owned browser execution remains unproven for
  unexamined sessions.
- The final inventory and review reports are retained in the Git-ignored
  `.agent-work/local-005/US02/` records. The current conversation's session
  event log supplies the call and worktree-creation evidence. Logs and
  artifacts can contain private paths and data and should not be published.

## 2026-12-02 follow-up

US02 was independently accepted at `cad9ee7` after the baseline and migration
repairs. The follow-up reused the integration checkout; no new worktree or F:
output directory was created. Historical worktrees and unrelated changes remain.

The coordinator transcribed a reported build-output location as a relative
test-runner argument without verifying the exact invocation. The reviewer's
suite launch then failed because the path was resolved relative to test
projects. Recording and verifying the absolute path before handoff would have
avoided that failed attempt. The earlier detailed review transcript was also
unavailable to the reviewer; its preserved verdict and failure inventory were
used without claiming the missing raw report existed.

One full suite took approximately 54 minutes, dominated by the Characters
integration assembly. No per-test timing established a more precise cause.
After a SQL-only test assertion repair, the independent reviewer reused
unchanged build, full-suite, frontend and browser evidence and reran the
affected SQL checks, rather than repeating the full suite. The suite's
32 skips and the independently exercised SQL and browser coverage remain
distinct in the result.

## Candidate improvements

1. Reuse an existing clean, owned worktree for sequential work. Before making
   another, record the concrete isolation need, owner and retirement
   condition; do not create one merely because a new ticket or reviewer
   exists. Final QA uses the frozen integration checkout unless isolation is
   demonstrably necessary.
2. Add a read-only worktree and artifact inventory command that reports
   registered paths, branch/commit, tracked and untracked state, ignored-data
   warnings, owner when recorded, logical size, and whether commits are
   integrated. Report unknowns explicitly. Any deletion remains a separate,
   explicitly authorized operation after checking ownership, active processes
   and uncommitted or ignored data; never infer safety from a clean Git status.
3. Before QA, record the exact snapshot, required checks and resource owners
   once. Batch review findings, reuse valid evidence, and run independent
   verification only for the affected snapshot and required acceptance scope.
   Record start, elapsed time, phase and concrete blockers at milestones.
4. Delegate browser QA to the reviewer. Prefer a small reusable, maintained
   journey with stable locators and bounded waits over many interactive calls.
   Capture a concise failure reason, timings and useful console/network
   evidence; do not retry an unchanged timeout without a diagnostic hypothesis.
   Keep independent acceptance and user-visible outcomes intact.
5. Consider a read-only session-summary script that streams event records and
   groups calls by agent, phase, duration and failure. Distinguish tool errors
   from command exit codes and configured timeouts from actual timeout
   failures. Preserve access controls and avoid exporting private logs. Test
   any script with representative logs before adopting it as a skill tool.
6. Preflight disk needs and reuse owned artifacts where safe. Keep outputs in
   the agreed workspace or session location by default; before using another
   drive, explain the location, expected footprint, retention and alternatives
   to the requester and obtain their approval. Track artifact ownership and
   cleanup separately from worktree ownership. Do not remove any existing
   directory or database merely because it looks temporary.
