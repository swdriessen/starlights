# Prototype scope and verification

## What happened

F05-US01 reached final QA before an unavailable Spellcasting dependency was
recognized as blocking its assigned Spell Recall work. The requester chose to
defer that work to US06 rather than expand the current prototype increment.
Separately, SQL QA initially stopped before running an available provider
fixture and later treated physical failure mechanisms as mandatory. After
executing SQL checks and tracing the approved requirements, the independent
reviewer corrected the SQL verdict.

## Impact and evidence

The story remained open while scope and evidence were reconciled. The
[Spell Recall assessment](../../.agent-work/local-005/US01/architecture/spell-recall-boundary-review.txt)
identified the missing production prerequisite; the independently reviewed
[deferral](../../.agent-work/local-005/US01/spell-deferral-review.txt) preserves
the feature requirement in US06. The
[SQL reconciliation](../../.agent-work/local-005/US01/acceptance/integrated-qa-sql-reconciliation-4cb8eb0.txt)
distinguishes required replay behavior from unmandated physical-failure
mechanisms and retains the actual test limitations.

## Improvements

- The [prototype increment guidance](../../docs/guidance/LOCAL-WORKFLOW.md#prototype-increments)
  now makes deferred adjacent dependencies explicit while preserving full
  feature acceptance and safety.
- Candidate: before final QA, map each story obligation to its production
  prerequisite and acceptance evidence. Execute safe available checks even
  when other evidence is missing, and cite the requirement for each blocker.
