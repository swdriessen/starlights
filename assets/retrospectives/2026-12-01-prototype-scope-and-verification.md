# Prototype scope and verification

## What happened

F05-US01 reached final QA before an unavailable Spellcasting dependency was
recognized as blocking its assigned Spell Recall work. The requester chose to
defer that work to US06 rather than expand the current prototype increment.
Separately, SQL QA initially stopped before running an available provider
fixture and later treated physical failure mechanisms as mandatory. After
executing SQL checks and tracing the approved requirements, the independent
reviewer corrected the SQL verdict. Individual Truesight content choices and
an unreachable score cap then required separate QA and architecture checks.

## Impact and evidence

The story remained open while scope and evidence were reconciled. The local
Spell Recall assessment identified the missing production prerequisite; its
independently reviewed deferral preserves the feature requirement in US06.
The local SQL reconciliation distinguishes required replay behavior from
unmandated physical-failure mechanisms and retains the actual test
limitations. These records are Git-ignored local evidence.

## Improvements

- The [prototype increment guidance](../../docs/development/PROTOTYPING.md#prototype-increments)
  now makes deferred adjacent dependencies explicit while preserving full
  feature acceptance and safety.
- The temporary [content verification guidance](../../docs/development/PROTOTYPING.md#prototype-content-verification)
  favors reusable mechanic tests, content validation and representative
  integration journeys over a bespoke journey for every entry.
- Candidate: before final QA, map each story obligation to its production
  prerequisite and acceptance evidence. Execute safe available checks even
  when other evidence is missing, and cite the requirement for each blocker.
