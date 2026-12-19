---
name: starlights-planning
description: Plan broad Starlights requests as verifiable user stories and dependency-aware tasks. Use for feature decomposition, implementation planning, or resuming an existing plan.
---

# Planning

Follow [local workflow](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md#work-hierarchy-and-plans)
and the invoking agent's assignment, tools and permissions. A plan is not
approval or permission to implement.

1. **Scope:** Read the request, roadmap, permissions and applicable approved
   requirements. Reuse valid plans and approvals on resume.
2. **Decompose:** For broad work, identify bounded, verifiable vertical stories
   and their dependencies. For each early slice, name an observable outcome
   and an end-to-end acceptance scenario, its essential prerequisites and
   owned follow-ups. If it cannot be split into a smaller useful slice,
   explain why. A prerequisite without a user-visible outcome needs its own
   verifiable result and the journey it unlocks. Map every requested outcome
   or flag it as unallocated. Record exclusions, open questions and evidence
   gaps; mark preliminary items as such. Estimate each story's total relative
   effort as XS, S, M, L or XL, considering scope, complexity and uncertainty;
   explain the basis and mark it unknown when evidence is insufficient. Revisit
   estimates when material evidence changes, recording the reason.
3. **Plan work:** Map criteria to tasks or integrated verification.
   Identify owners, paths, dependencies, focused checks, resource isolation,
   completion evidence and blockers. For parallel work, identify the initial
   ready tasks, the prerequisites and integration evidence that unlock each
   dependent task, and any shared ownership or resources requiring sequencing.
   Include required architecture probes, final build, full test suite and
   integrated QA as applicable. During prototyping, apply
   [proportionate verification](../../../docs/development/PROTOTYPING.md#proportionate-prototype-verification)
   and assign nonblocking gaps to follow-up work.
   When persisted state is affected, classify relevant data as
   current-increment, older-build or unknown; identify required preservation
   and visible failure behavior under the applicable compatibility policy
   before planning migration. Unknown data is not assumed disposable.
4. **Check and report:** Use identifiers when needed for coordination.
   Check dependencies for unknowns and cycles, identify safe
   parallelism and report uncovered outcomes and blockers. Save only assigned
   plan records; per-story state lives in `plan.md` and handoff packets.
