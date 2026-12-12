---
name: starlights-implement
description: 'Start or resume coordinated Starlights feature delivery when orchestration is explicitly requested, an existing orchestrated delivery is resumed, or work needs coordinated assignments. Handle small, clearly scoped fixes, removals, test cleanups and documentation edits directly instead.'
---

# Implement a ticket

Use this workflow for explicit orchestration, resuming coordinated delivery or
work needing coordinated assignments. For a small, clearly scoped edit, perform
the change directly with the applicable skills and checks; stop here instead of
starting orchestration. Direct execution preserves required review gates and
requester restrictions.

Read repository [AGENTS.md](../../../AGENTS.md) and [local workflow](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md).

1. Use the supplied ticket text or file path as the request, or the user's request when no ticket was supplied. Ask only for information needed to bound the work.
2. **Route once:** If you are already `starlights-orchestrator` coordinating this request, continue its workflow directly; no implementation-ticket handoff or nested orchestrator is needed. If another known active orchestrator owns the request, send the continuation to that execution instead of creating a duplicate. Otherwise, invoke `starlights-orchestrator` with the ticket and the request to start or resume implementation.
   Preserve the ticket's scope, requester-stated restrictions and existing records in every branch; distinguish intake-only limits from implementation permissions. If an existing restriction's scope is unclear, ask the requester before acting on the affected operation. Resume from the recorded gate without restarting intake or repeating unchanged approvals. Apply [decision triage](../../../docs/agentic-workflow/SPECIFICATION-PROCESS.md#decision-triage), including it in any handoff so specialist evidence and technical recommendations precede requester questions.
3. Let the orchestrator obtain independent specification, architecture and QA review where applicable, and proceed without routine requester approval. Escalate only real blockers; ticket confirmation alone does not grant Git or network permissions.
4. If the orchestrator stops before delivery, follow
   [execution recovery](../../../docs/agentic-workflow/LOCAL-WORKFLOW.md#progress-and-bounded-escalation)
   and continue the accepted outcome when safe. Report a specific unresolved
   constraint if continuation is unavailable. Do not claim completion until
   independent verification establishes delivery.
