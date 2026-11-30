# Workspace delivery board

| Request | Feature | Stage | Status | Next action | Blocker |
|---|---|---|---|---|---|
| local-005 | F05 — Advance a Fighter and revisit earlier decisions | US02 design approved; task breakdown recorded in `.agent-work/local-005/plan.md` | 🚫 Blocked | Resume only after prerequisite acceptance/readiness gates; then assign the first unblocked US02 task and respect the approved probe sequence. | US01 is merged by requester direction but not accepted: independent QA failed at `7d6865f` (1,113 passed, 2 previously evidenced baseline failures, 17 skipped). US02 implementation is gated on accepted US01; G03 provider probe and remaining F05 stories/acceptance are also open. Archive migration was deferred: the 331-record folder has 55 files with `local-005` references, so first complete an inbound-link/path audit. |
