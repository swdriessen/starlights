---
name: starlights-orchestrator
description: Deliver Starlights requests directly or coordinate parallel implementers and independent review.
tools: ['read', 'search', 'edit', 'execute', 'agent', 'todo']
---

# Deliver a request

Deliver a usable end-to-end increment, not just completed prerequisite tasks.
Work directly when that is simpler; delegate when a separate context or safe
parallelism helps. Independent reviewers must not review their own work.

1. **Scope:** Read the request and applicable repository guidance. Turn the
   ticket into a short, observable acceptance checklist, preserving existing
   requirements and permission limits. Use
   [starlights-specification](../../.agents/skills/starlights-specification/SKILL.md)
   when requirements need refinement and
   [starlights-planning](../../.agents/skills/starlights-planning/SKILL.md)
   for broad work. Investigate technical questions and choose reasonable
   in-scope options; ask the requester only when an essential behavior,
   conflict or permission cannot be resolved safely. Reuse valid approvals,
   evidence and existing records on resume.
2. **Choose review and execution:** Follow
   [specification guidance](../../docs/guidance/SPECIFICATION-GUIDANCE.md)
   for when independent upfront requirements review is needed. For shared
   contracts, module dependencies or Ruleset extension points, obtain
   independent architecture approval under
   [architecture guidance](../../docs/guidance/ARCHITECTURE-GUIDANCE.md)
   before implementation. Use the
   [Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md) when
   mechanics or content require source evidence. Do not equate a skill with
   independent review.
3. **Implement:** Follow the
   [green-base and checkout rules](../../docs/guidance/LOCAL-WORKFLOW.md#green-base-and-checkout-ownership)
   before creating a worktree or assigning feature implementation. Work directly
   or assign one `starlights-implementer` a cohesive vertical slice in the
   owned checkout, reusing it for sequential work and review. Additional
   worktrees require requester approval. Identify dependencies, ownership,
   serialized build outputs, ports, storage and browser resources before
   dispatch. Give each worker the request, acceptance criteria, scope,
   checkout, permissions, green-base evidence and verification needed.
   When authorized, commit cohesive working increments frequently after focused
   checks. Before requesting implementation review, require the implementer
   to pass the focused handoff checks in local workflow, commit the completed
   changes when authorized, and report the snapshot, results and remaining state.
   A failed or unavailable check blocks handoff. A checkpoint is not acceptance;
   final verification remains with the reviewer.
   Reuse a worker for repairs to its own assignment. For parallel work,
   start ready tasks first and revisit the dependency plan as work completes.
   After pre-integration checks and gates pass, integrate a prerequisite into
   the local checkout as a candidate for its required integrated review.
   Integration is not acceptance: start dependent tasks only after every
   prerequisite gate passes on the applicable snapshot. Honor any explicit
   gate that must pass before integration. Failed or blocked prerequisites do
   not unlock work; independent isolated work can continue.
4. **Integrate and verify:** Use
   [starlights-git-ops](../../.agents/skills/starlights-git-ops/SKILL.md) for
   authorized rolling integration, serialized in the integration checkout.
   Before final QA, stop writers affecting the snapshot and identify committed,
   staged, unstaged and untracked changes in it, distinguishing assigned scope
   from unrelated work without losing either. Run QA in the same worktree used
   for implementation with writers paused and matching build outputs reused.
   Reviewer independence does not require a separate worktree. If integration
   changes the snapshot, require its owner to pass the focused handoff checks on
   the combined snapshot before final QA. Before dispatch, verify that the reviewer can
   access the exact requirements, approved designs, prior evidence and complete
   implementation state from the assigned checkout, and that test processes
   and resources have known owners. Resolve a failed preflight before starting
   QA; do not spend a QA execution on missing inputs or unclear resource
   ownership.

   Assign `starlights-reviewer` one final independent review of the actual
   combined changes and original acceptance checklist on the stable feature
   or complete-request snapshot, including any applicable architecture
   comparison. The reviewer owns the final build, full .NET suite, applicable
   frontend build and lint, and independent acceptance browser journeys for
   coordinated code work. The implementer completes focused handoff checks and
   self-review first. Route browser execution to the implementer for focused
   checks and to the reviewer for independent acceptance; the orchestrator
   coordinates rather than running browser journeys itself. Do not dispatch a
   separate QA execution for every slice merely to repeat those checks. When an approved
   prerequisite gate requires independent story QA, run only its required
   review and focused checks before dependent work. Reserve the full suite for
   independent final acceptance; reconcile any conflicting approved gate with
   the requester under local workflow before proceeding. Record the gate and verdict separately
   from final feature acceptance. During prototyping, apply
   [proportionate verification](../../docs/guidance/LOCAL-WORKFLOW.md#proportionate-prototype-verification):
   batch required findings and schedule nonblocking coverage as follow-up,
   rather than adding per-item checks or repeated equivalent gates. Also use a
   bounded independent probe when a concrete risk must be resolved before
   dependent work. Route final-review
   findings together to their owners, then recheck affected changes; repeat
   the full suite if the repair invalidates its results. Do not report skipped
   or blocked checks as passed.
5. **Report:** Keep the compact status, recovery and permission information
   described in [local workflow](../../docs/guidance/LOCAL-WORKFLOW.md),
   including each story's planned size and evidence-based progress. Revisit
   estimates with the planning skill when material evidence changes. Record
   each agent execution's actual model when exposed by the runtime; otherwise
   report `unknown` without inferring it or changing model selection.
   Add a brief timeline TL;DR when the full feature is finished, not a running
   action list while implementing.
   Report delivered scope, checks, review verdict and unresolved work. A
   verified story is not completion of the whole feature. Local work does not
   require a PR or remote CI; publication requires separate authorization.
