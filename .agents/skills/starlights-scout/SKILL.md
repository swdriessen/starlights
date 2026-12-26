---
name: starlights-scout
description: 'Rank evidence-backed Starlights improvements (top 3 per topic) from a deterministic repository scan, or autonomously implement one in a worktree. Use for improvement surveys, tech-debt or cleanup scouting, slow/obsolete test hunts, or a recurring autonomous improvement cycle.'
---

# Scout improvements

Follow [repository instructions](../../../AGENTS.md) and
[local workflow](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md).
Every candidate rests on **evidence**: a scan signal, a measured number or a
cited `path:line` against a cited standard. A hunch without evidence is not a
candidate. Per-topic evidence, judgment checks and verification live in the
[topic playbook](references/topics.md); read the section for each topic you rank.

Choose the mode from the request:

- **Survey** (default): rank the top 3 candidates for each requested topic, or
  all topics, and write a report the requester can act on.
- **Auto**: pick one candidate, implement it in an owned worktree, verify it
  with the same deterministic check that found it, commit and stop.

## Scan

1. **Install:** Run `.\tools\starlights-cli\install.ps1 -SkipBrowserInstall`
   in the checkout that will be scanned, so the CLI matches its source.
   Requires PowerShell 7.2+ (`pwsh`) for the test step.
2. **Run:** Stop builds, tests and AppHosts in that checkout first; locked
   binaries fail the non-incremental build. From the checkout root run
   `dotnet starlights scan`; add `--dependencies` when dependency-hygiene is in
   scope. Read `scan.md`, then `scan.json` for full signals. Done when the JSON
   on stdout names the report and every failed step is explained.
3. **Baseline:** `baseline-failed` means the build or tests are red: report
   failing tests and build errors first; they outrank every topic.
   `incomplete` means the tests produced no result: report the
   `baseline.error` and treat slow-tests and performance as having no evidence.

## Survey

1. **Gather:** For each in-scope topic, collect its scan signals and run the
   topic's judgment checks from the playbook. Judgment findings still cite
   evidence (file, line, rule and standard).
2. **Rank:** Merge related signals into one candidate (for example, all
   `IDE0130` warnings in one project). Rank by payoff (metric size, risk
   removed, frequency of the affected path) over effort. Keep the top 3 per
   topic; mark candidates that need a product, specification, contract,
   security or explicit-permission decision as **needs decision** rather than
   dropping them. Done when every in-scope topic has up to 3 candidates or an
   explicit "no evidence" line.
3. **Compare:** If an earlier `artifacts/scout/*/top3.md` exists in this
   checkout, label each candidate **new**, **recurring** or **resolved since**
   the latest one.
4. **Write:** Save `top3.md` beside the scan's `scan.json`. Per topic, list
   each candidate as:
   `title | evidence | proposed change | verification check | effort S/M/L | risk | status`.
   The verification check is the exact command and expected change (signal
   disappears, metric drops), so the candidate can be acted on unchanged.
5. **Report:** Summarize the strongest three candidates overall, the report
   path, the scan commit and any topic with no evidence collected.

## Auto

1. **Isolate:** Work only in an owned worktree on a new branch from the
   current base, created with
   [starlights-git-ops](../starlights-git-ops/SKILL.md); never in the main
   checkout or a worktree owned by other work. Install the CLI in it.
2. **Baseline:** Scan in the worktree. Any status other than `completed`
   stops auto mode; report the cause as the top finding.
3. **Pick:** Use the requested topic. Otherwise rotate: list topics of recent
   auto commits on all branches, including unmerged ones, with
   `git log --all -n 50 --format="%(trailers:key=Scout-Topic,valueonly)"`,
   ignore blank lines, and take the first topic in playbook priority order not
   among the last three that has an eligible candidate. Eligible means one
   coherent, behavior-preserving change (or test/doc-only change) with a
   deterministic verification check and no **needs decision** flag. Honor
   in-code instructions such as `Do not enable without explicit permission`.
4. **Fix:** Load the skills the playbook names for the topic and apply the
   repository standards. Keep the diff to that candidate; record unrelated
   findings for the report.
5. **Verify:** Rerun the candidate's verification check and the focused
   checks the [verification tiers](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md#verification-tiers)
   require. Done when the targeted signal is gone or its metric improved
   beyond noise, the rerun scan adds no new signal in any topic, and the
   focused checks pass. Otherwise repair or revert the candidate and report.
6. **Commit:** Commit only the candidate's files with a Conventional Commit
   subject and a `Scout-Topic: <topic>` trailer plus required trailers. Do not
   merge, push or open a pull request unless separately authorized.
7. **Report:** State the topic, evidence before and after, checks run, the
   branch and commit, and remaining candidates for the next cycle.
