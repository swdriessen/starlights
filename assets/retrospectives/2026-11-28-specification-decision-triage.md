# Retrospective: technical questions escalated as product decisions

## What happened and impact

The local-003 shared-content refactor reached specification revision 2 and
stopped on requester decisions about validation profiles, Ruleset identity and
TEST evidence. The requester had to question why specialists could not resolve
these items and paused implementation to improve the workflow.

## Evidence and root cause

- The [ticket](../../.agent-work/local-003/request.md) requires a focused,
  behavior-preserving extraction, Ruleset-owned registration and meaningful
  DND5E5/TEST verification. It excludes format redesign and new gameplay.
- The backend findings (historical local path:
  `.agent-work/local-003/specification-input-backend.md`)
  identify real catalog/direct-loader differences; the
  Ruleset findings (historical local path:
  `.agent-work/local-003/specification-input-ruleset.md`)
  explain why empty TEST content cannot prove nonempty declaration support.
- The [draft](../../.agent-work/local-003/specification.md) turns these findings
  into broad D1-D3 requester questions, rather than separating compatibility
  evidence, technical recommendations and an actual requirement conflict.
- Specification guidance and both coordinating agents required consequential
  clarification but lacked an operational classification and escalation test.
  The follow-up explanation also incorrectly treated empty TEST evidence as
  necessarily sufficient and preservation as resolving every domain conflict.

**Evidence availability, 2026-12-02:** Request-record references are Git-ignored,
local and nonportable. The two findings paths above no longer resolve in this
checkout; their reported observations are retained as history, not newly
verified evidence. The lesson and applied decision-triage policy are described
here without requiring those records.

## Improvements applied and candidate verification

Decision triage now lives in
[specification guidance](../../docs/agentic-workflow/SPECIFICATION-PROCESS.md#decision-triage).
The author, orchestrator and intake/implementation skills point to it. It assigns
evidence and technical choices to specialists, requires concrete consequences
before escalation, preserves exact-draft approval and independent architecture
review, and keeps test-only fixtures distinct from product gameplay.

On the next workflow execution, verify the four triage examples against the
worker reports and requester questions. Expect metadata profiles and fixture
design to produce specialist recommendations, index disposition to remain in the
technical proposal, and only an unresolved requirement conflict to escalate.
This documentation change is not evidence that a fresh agent run follows it.
