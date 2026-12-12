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
   [specification authoring process](../../docs/agentic-workflow/SPECIFICATION-PROCESS.md)
   for when independent upfront requirements review is needed. For shared
   contracts, module dependencies or Ruleset extension points, obtain
   independent architecture approval under
   [architecture standard](../../docs/standards/ARCHITECTURE.md)
   before implementation. Use the
   [Ruleset skill](../../.agents/skills/starlights-ruleset/SKILL.md) when
   mechanics or content require source evidence. Do not equate a skill with
   independent review.
3. **Implement:** Follow the
   [green-base and checkout rules](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#green-base-and-checkout-ownership)
   before creating a worktree or assigning feature implementation. Work directly
   or assign one `starlights-implementer` a cohesive vertical slice in the
   owned checkout, reusing the feature worktree for integration and review.
   Apply the worktree and baseline rules in local workflow. Identify dependencies,
   ownership, serialized build outputs, ports, storage and browser resources
   before dispatch. Give each worker the request, acceptance criteria, scope,
   checkout, permissions, baseline evidence and verification needed.
   Name the production entry point and end-to-end acceptance check for the
   assigned journey. Assign the worker to connect the necessary layers and
   run that check before handoff, or report a concrete blocker or execution
   limit. For an essential prerequisite that cannot run the journey alone,
   identify its verifiable result and the journey it unlocks. Intermediate
   checkpoints support recovery, not a new assignment for each prerequisite.
   When authorized, commit cohesive working increments frequently after focused
   checks. Before requesting implementation review, require the implementer
   to pass the focused handoff checks in local workflow, commit the completed
   changes when authorized, and report the snapshot, results and remaining state.
   A failed or unavailable check blocks handoff. A checkpoint is not acceptance;
   final verification remains with the reviewer.
   If two consecutive continuations of the same assignment leave the same
   observable acceptance scenario failing or unverified, reassess before the
   next continuation. Trace the missing production path and essential
   prerequisites; choose a smaller safe increment, a specific next
   hypothesis and check, or report a concrete blocker. If investigation is
   needed, identify the evidence it must produce and how it unblocks the
   journey, then resume implementation against the same acceptance check.
   Record the decision and preserve required safety and independent review
   gates. Do not treat passing prerequisite checks alone as delivery of the
   scenario.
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
   Prepare the stable combined snapshot and verify the
   [QA handoff](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#qa-handoff-and-repairs)
   before dispatching `starlights-reviewer`. Supply the original acceptance
   checklist, approved designs and passing implementer evidence; resolve
   preflight blockers with their owners first.

   Select final QA, prerequisite review or a bounded probe under the canonical
   [verification gates](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#gates-and-local-delivery).
   Assign the reviewer independent acceptance and any applicable architecture
   comparison. Route browser execution to the implementer for focused checks
   and to the reviewer for independent acceptance; the orchestrator coordinates
   rather than running browser journeys itself.
   Apply [proportionate prototype verification](../../docs/development/PROTOTYPING.md#proportionate-prototype-verification)
   where applicable. Route findings together to their owners and require the
   repaired snapshot to satisfy the same handoff before returning it to QA.
5. **Report:** Keep the compact status, recovery and permission information
   described in [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md),
   including each story's planned size and evidence-based progress. Revisit
   estimates with the planning skill when material evidence changes. Record
   each agent execution's actual model when exposed by the runtime; otherwise
   report `unknown` without inferring it or changing model selection.
   Add a brief timeline TL;DR when the full feature is finished, not a running
   action list while implementing.
   Report delivered scope, checks, review verdict and unresolved work. A
   verified story is not completion of the whole feature. Local work does not
   require a PR or remote CI; publication requires separate authorization.
