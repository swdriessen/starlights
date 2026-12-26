# Handoff packets

## Contents

- [Rules](#rules)
- [Handoff](#handoff)
- [Verdict](#verdict)
- [Stop](#stop)

A packet is the only state that crosses an agent boundary. The implementer writes
handoff and stop packets; the verifier returns a verdict that the implementer
saves unchanged below the handoff it answers. Together with `request.md` and
Git history, the latest packet is the resumable state of a request; see
[records and recovery](./LOCAL-WORKFLOW.md#records-and-recovery).

## Rules

- Store packets as `.agent-work/<request-id>/handoffs/NNN-<kind>.md`, numbered
  in order. Small direct work may pass the packet in the conversation instead.
- Make each packet self-contained. Link evidence; do not paste full logs.
- Report actual results. A failed, skipped or unavailable check is listed as
  such, never as passed.
- Never edit an earlier packet; supersede it with a new one.

## Handoff

```markdown
# Handoff NNN: <slice>

- Request: <path to request.md, or the request text for direct work>
- Base and commit: <base SHA>..<commit SHA>; working tree clean: yes/no
- Implementer model: <model or unknown>
- Kind: delivery | design check | specification review
- Tier: focused | full, because <basis>
- Approved designs and specifications: <paths and reviewed revisions, or none>

## Acceptance
| Criterion | Evidence (test, check or journey) |
| --- | --- |

## Restrictions and deferrals
<Current requester restrictions, prohibited checks and deferred work>

## Test-first evidence
<For each new behavior test: name and its failure output before the change,
or why test-first did not apply>

## Checks run
| Command | Result |
| --- | --- |

## Open questions and known gaps
<Or none>
```

## Verdict

```markdown
# Verdict for handoff NNN

- Verdict: passed | failed | blocked | approved | rejected
- Verifier model: <model or unknown>
- Reviewed: <commit or proposal revision>; unchanged during review: yes/no

## Criteria
| Criterion | Result | Evidence |
| --- | --- | --- |

## Findings
1. <Blocking: requirement, location, reproduction, impact>

## Follow-ups (nonblocking)

## Not verified
<Scenarios or checks not executed, and why>
```

## Stop

Write a stop packet before stopping for any reason other than delivery.

```markdown
# Stop NNN: <slice>

- Request and base: <path to request.md>; base <SHA>
- Commit: <SHA>; uncommitted changes: <paths, or none>
- Approvals and verdicts in force: <packet paths and reviewed revisions, or none>
- Test-first evidence so far: <packet path or summary, or none>
- Running processes or held resources: <owner, ports, fixtures, or none>
- Works: <observable behavior that passes>
- Failing or unverified: <targeted scenario and current result>
- Next step: <the next missing production connection or check>
- Blocker or question: <or none>
```
