# Local-005 resume: lifecycle design and record layout

## What happened and impact

Resuming local-005 showed a requester-directed US01 merge but no acceptance:
the independent QA report at `7d6865f` remains failed (1,113 passed, 2
previously evidenced baseline failures, 17 skipped). No prior worker was
assumed active. US02 could safely proceed through design and planning, but
implementation remained gated on US01 acceptance and provider evidence.

The first US02 HP-ledger/operation-lifecycle proposal was rejected three times
before an exact composite was independently approved. The findings successively
exposed: prepare/confirm/cancel identity and fingerprint ambiguity; missing
preview and legacy receipt persistence/replay rules; and lifecycle/status
nullability and recovery mismatch with the existing operation row. The v4
amendment resolved the last finding by separating preview lifecycle from the
nullable accepted-processing status and preserving legacy status values. No
implementation or provider probe was performed.

The canonical `.agent-work/local-005` folder contained 331 files; 55 files
referenced `local-005/`. Moving the legacy flat records without a complete
reference inventory could break links or make rejected/failed gate history
look completed. No existing records were moved. New active US02 records are
under `US02/`; the status, plan and approved revision-5 requirements remain at
the feature root. The current status was reduced to the requester-required
indicator and two tables. The local record checker initially failed because it
required approval metadata duplicated in status; the checker was updated to
use the canonical review record while validating any duplicate status fields,
and its tests plus the local-005 check passed.

## Evidence

- US02 proposals and independent verdicts:
  `.agent-work/local-005/US02/design-hp-ledger-operation-lifecycle-v1.md`
  through `design-hp-ledger-operation-lifecycle-v4.md` and corresponding
  architecture review reports. V1–v3 were rejected; the v3+v4 composite was
  approved with bound SHA-256 values in
  `architecture-review-hp-ledger-operation-lifecycle-v4.md`.
- The approved requirement remains
  `.agent-work/local-005/specification-revision-5.md`; its revision and hash
  were not changed.
- The task breakdown and current dependency/permission notes are in
  `.agent-work/local-005/plan.md`; the compact status is in `status.md`.
- Record-layout inventory: 331 files and 55 files with `local-005/` references
  at the time of the audit. No pre-existing request records or historical
  approvals/reports were moved or rewritten.
- `tools/tests/check-local-request-records.tests.ps1` passed, including a
  table-only status fixture; `tools/check-local-request-records.ps1
  -RequestFolder ./.agent-work/local-005` confirmed revision-5 approval
  consistency. These are record checks, not product tests or acceptance.
- The parent factory instructions/protocol and template paths were not
  present in this checkout; the repository's own `AGENTS.md` and
  `docs/guidance/LOCAL-WORKFLOW.md` were read. The workspace board was created
  from the available local state; it could not be matched against the
  unavailable external template.

## Candidate improvements

- Before requesting architecture review of a durable operation lifecycle,
  require a table for every persisted state with key, fingerprint version,
  expected/accepted revision, payload, nullability, unique indexes, replay
  behavior and restart recovery.
- Inspect the actual legacy operation entity, migration, fingerprint inputs,
  lookup order and status values before proposing a preview extension. Preserve
  a defined legacy replay path; never infer request type from a hash.
- Require the proposal to describe correction provenance and pending behavior
  for every gain method, not just application rolls.
- For existing request archives, inventory inbound links and hashes before
  moving files. Treat `_completed` as artifact lifecycle, not story acceptance;
  retain current requirements, plan, status and unresolved failures at the
  feature root. Apply the new local-workflow convention to new feature records
  and defer bulk movement until the complete link graph is auditable.
- Ensure required factory instructions/templates are available in the
  assigned workspace before claiming the factory protocol was followed.
