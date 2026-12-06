# F05 prototype scope and autonomous delivery

## Contents

- [What happened and impact](#what-happened-and-impact)
- [Evidence and analysis](#evidence-and-analysis)
- [Candidate improvements](#candidate-improvements)
  - [1. Reconcile requester scope before resuming a frozen plan](#1-reconcile-requester-scope-before-resuming-a-frozen-plan)
  - [2. Require a vertical-slice checkpoint after repeated gates](#2-require-a-vertical-slice-checkpoint-after-repeated-gates)
  - [3. Distinguish active work, waiting and completed delivery](#3-distinguish-active-work-waiting-and-completed-delivery)

## What happened and impact

The requester asked to continue F05 and stated that migration or updates from
old content were not needed during prototype development. The assistant
continued an existing Fighter content-pin migration story instead of
reconciling that direction with the frozen story and prototype policy.
It implemented and reviewed substantial migration prerequisites, but did not
deliver the migration API, UI or a completed F05 story. The requester later
confirmed that migration and backwards compatibility were not wanted during
prototyping.

The current session log records the continuation request at 2026-12-05
16:23 UTC and the last assistant response before an overnight gap at
2026-12-06 02:56 UTC: approximately 10 hours 33 minutes of elapsed wall
time. It records no events between 02:57 and 10:19 UTC. Elapsed time is not
agent execution time; background activity outside this log and the cause of
the gap are unknown.

The requester subsequently clarified the immediate goal: get an end-to-end
prototype running with a stable-enough content structure, rather than finish
all SRD content, customization or Rulesets first. The current
[prototype goal](../../docs/development/PROTOTYPING.md#prototype-goal) records
that direction; this clarification does not change the historical observations.

## Evidence and analysis

- At 15:55 UTC on December 5, the requester said old content did not need
  migration or updating during prototyping. The assistant's subsequent
  handoff narrowed this to older application-build saves, while treating
  content-pin migration as required. The
  prototype policy at the time explicitly made that distinction, and the
  historical frozen F05 criterion required migration. That policy has since
  been superseded; see the [current prototype policy](../../docs/development/PROTOTYPING.md#content-and-schema-compatibility).
  The assistant should have surfaced the conflict with
  the requester's broader wording rather than silently choosing the
  document's narrower interpretation.
- The [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  already calls for bounded escalation, and the
  [prototype increment policy](../../docs/development/PROTOTYPING.md#prototype-increments)
  already calls for useful increments and deferral of nonessential adjacent
  capabilities. The run did not adequately apply these existing instructions.
- The assistant and delegated agents completed useful reviewed code, but
  repeatedly pursued prerequisite designs and repairs without delivering a
  usable migration journey. The local, nonportable
  [status record](../../.agent-work/local-005/status.md) documents the
  historical gates and reports; it still contains the prior migration scope
  and must not be read as the requester's current direction.
- From 02:02 to 02:51 UTC on December 6, the session recorded five
  consecutive migration HTTP design reviews and revisions. At 02:40 UTC,
  the assistant asked about a timeout affecting ordinary edits and a
  settlement action. Those were consequential product decisions in the
  proposed design, not proof that migration was necessary for the user's
  prototype. Further restore and notification complications arose from that
  same path.
- The last response at 02:56 UTC suggested a partial API while leaving
  decisions open. The next recorded requester message was at 10:19 UTC.
  The log does not establish whether a runtime, scheduling, process or
  interaction limitation caused the intervening inactivity. It does show
  that the assistant returned control without delivering the requested story.
- Some reviews found actual defects, including a decoder ambiguity and
  malformed-source diagnostics. The lesson is not to waive independent
  review or ignore safety failures; it is to validate the product scope and
  choose a proportionate delivery path before accumulating such work.

## Candidate improvements

### 1. Reconcile requester scope before resuming a frozen plan

- **Proposal:** At the existing specification decision-triage step, require a
  brief explicit comparison of the latest requester direction with the
  active acceptance criteria, including examples of what is excluded. If
  they conflict or a material distinction is ambiguous, resolve it before
  assigning implementation; preserve the historical verdict rather than
  treating it as authority over later requester direction.
- **Rationale:** The requester mentioned old content, while the handoff
  silently narrowed the exception to application builds. Subsequent
  checkpoints propagated that narrowing.
- **Verification:** Run a scenario where a requester excludes all prototype
  migrations but a frozen criterion requires a content-pin migration. Expect
  a reconciled scope or a focused question before any migration assignment.
  A separate scenario excluding only application-build compatibility must not
  silently waive an explicitly requested content-pin migration.
- **Outcome:** The [decision-triage procedure](../../docs/agentic-workflow/SPECIFICATION-PROCESS.md#decision-triage)
  now compares the latest direction with active criteria before assignment.
  A document walkthrough of both scenarios preserves the broad exclusion
  and, for a narrower old-build-only request, retains independently required
  content-pin behavior unless another applicable policy excludes it. This is
  a walkthrough, not evidence of agent execution.

### 2. Require a vertical-slice checkpoint after repeated gates

- **Proposal:** At the existing bounded-escalation checkpoint, reassess
  whether each prerequisite is essential to a usable current increment after
  repeated rejected designs or expanding dependencies. Batch findings,
  consider a simpler in-scope path and explicitly record the next
  user-observable outcome. Retain mandatory architecture and safety gates.
- **Rationale:** Five HTTP design revisions explored watchdogs, restore
  fencing and notification supervision before the migration scope itself was
  revalidated. Existing guidance already calls for useful prototype
  increments; the proposed check targets its observed nonapplication.
- **Verification:** Simulate successive design rejections with a nonessential
  dependency. Expect a documented delivery alternative or explicit blocker,
  without labeling an unverified safety gate passed.
- **Outcome:** The [bounded-escalation checkpoint](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  now asks for an essential-prerequisite reassessment and next visible
  increment. A document walkthrough of repeated rejections identifies a
  smaller in-scope path or blocker without waiving independent review. This
  does not measure future delivery time or prove agents will follow it.

### 3. Distinguish active work, waiting and completed delivery

- **Proposal:** For background handoffs, report whether work is running,
  whether an automatic notification will resume it, and which concrete
  decision or required gate stops independent progress. When the runtime
  cannot guarantee autonomous resumption, say so rather than implying
  continued execution.
- **Rationale:** The session contains many final responses while agents were
  working, then an overnight period with no logged events. The log does not
  identify why the gap occurred or prove an autopilot defect.
- **Verification:** Exercise a background completion and a genuine
  decision-blocked case; compare reported state with actual notifications and
  resume behavior. Measure elapsed and active time separately.
- **Outcome:** The [background handoff wording](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
  now distinguishes running, decision-blocked, stopped and verified work,
  and requires resumption uncertainty to be reported. A document walkthrough
  covers these states; no runtime notification or autonomous-resumption
  behavior was tested.
