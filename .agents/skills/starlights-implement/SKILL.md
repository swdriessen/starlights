---
name: starlights-implement
description: Start or resume the Starlights implementation workflow from a user-supplied ticket or local request; reuse its orchestrator and preserve approval and review gates.
---

# Implement a ticket

Start work from the ticket the requester supplied. Read repository [AGENTS.md](../../../AGENTS.md) and [local workflow guidance](../../../docs/guidance/LOCAL-WORKFLOW.md).

1. Use the supplied ticket text or file path as the request. If no ticket is available, ask the requester for it.
2. **Route once:** If you are already `starlights-orchestrator` coordinating this request, continue its workflow directly; no implementation-ticket handoff or nested orchestrator is needed. If another known active orchestrator owns the request, send the continuation to that execution instead of creating a duplicate. Otherwise, invoke `starlights-orchestrator` with the ticket and the request to start or resume implementation.
   Preserve the ticket's scope, requester-stated restrictions and existing records in every branch; distinguish intake-only limits from implementation permissions. If an existing restriction's scope is unclear, ask the requester before acting on the affected operation. Resume from the recorded gate without restarting intake or repeating unchanged approvals. Apply [decision triage](../../../docs/guidance/SPECIFICATION-GUIDANCE.md#decision-triage), including it in any handoff so specialist evidence and technical recommendations precede requester questions.
3. Let the orchestrator obtain independent specification, architecture and QA review where applicable, and proceed without routine requester approval. Escalate only real blockers; ticket confirmation alone does not grant Git or network permissions.
4. Report whether implementation started or is blocked at a required gate. Do not claim completion until the orchestrator reports verified delivery.
