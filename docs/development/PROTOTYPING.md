# Prototyping phase policy

## Contents

- [Prototype goal](#prototype-goal)
- [Prototype increments](#prototype-increments)
- [Prototype content verification](#prototype-content-verification)
- [Proportionate prototype verification](#proportionate-prototype-verification)
- [Performance measurement](#performance-measurement)
- [Application-build compatibility](#application-build-compatibility)
- [Content and schema compatibility](#content-and-schema-compatibility)
- [Release transition](#release-transition)

**Status:** Temporary development policy. Replace it with an independently
reviewed release compatibility contract before the first product release, then
remove this document and its links.

Apply this policy to planning, design, implementation and QA before the
first product release. It owns prototype scope, verification and saved-Character
compatibility policy. Use it alongside the
[integration testing standard](../standards/INTEGRATION-TESTING.md).

## Prototype goal

The immediate goal is a working end-to-end Character builder using a
manageable subset of one Ruleset and a content structure stable enough to
build on. This is a prototype checkpoint, not the complete first release.
Full SRD coverage, broad customization and additional Rulesets are later
outcomes, not prerequisites for this first run.

The checkpoint must demonstrate the real application and content pipeline:
start the application, load the selected current content, create a
representative Character, make a supported decision, view the resulting
sheet, save it, reopen it and make a further edit. The current content
structure must load and validate consistently for that journey; this does not
freeze the format or promise compatibility across prototype revisions.
Record the selected supported path, verification evidence and known limitations.

The prototype need not be perfect. Content and Character-building issues
outside the selected journey may be recorded and resolved later. Fix issues
that prevent the selected journey, cause silent incorrect results on that
journey, threaten ownership or saved data, or hide failures before claiming
the checkpoint. Report unsupported or unresolved behavior explicitly rather
than presenting it as supported. A checkpoint pass does not complete an
unfinished feature or waive its later acceptance criteria.

Choose the next increment and its essential dependencies against this goal.
Reconcile conflicting story criteria and defer nonessential breadth through
the existing requirements process before implementation; do not turn full
feature coverage into a prerequisite for the prototype checkpoint.

## Prototype increments

Until the first product release, deliver useful increments without expanding
them to implement unavailable adjacent capabilities. When a missing dependency
is not essential to the current story's core outcome, defer its dependent
behavior to a later planned story and record the owning story, prerequisites
and remaining acceptance. Keep unavailable behavior explicitly unsupported;
do not fabricate results or present it as complete.

Update the affected plan and acceptance boundaries, and obtain independent
requirements review when the change meets the
[review criteria](../agentic-workflow/SPECIFICATION-PROCESS.md#review-and-handoff). Ask the
requester if no suitable follow-up exists, the dependency is essential to the
requested outcome, or the request explicitly requires it now. Deferral does
not waive ownership, data safety, correctness or current-increment tests, and
the parent feature remains incomplete until its full requirements pass.
Remove this temporary policy when the release contract is adopted.

## Prototype content verification

Test supported mechanics and their boundaries in reusable, parameterized
tests, with representative integration journeys through the actual content
pipeline. Include non-built-in content fixtures so supported mechanics do not
depend on particular names or bundled entries.

Validate affected content files through the applicable loader and shared
validators, including identities, supported declarations, references and
explicit errors for malformed or unsupported data. Exercise invalid input and
system-preservation behavior in the shared test suite. Do not require a bespoke
test or full player journey for every individual content entry. Validate bundled
Ruleset claims against their sources when material; structural validation does
not prove an entry's meaning or a homebrew author's intent.

When an approved acceptance criterion explicitly requires individual content
cases, reconcile that scope through
[requirements review](../agentic-workflow/SPECIFICATION-PROCESS.md#review-and-handoff) rather
than silently dropping it. Record unverified behavior and preserve focused
regression tests for actual bugs.

## Proportionate prototype verification

Before implementation and QA, map the requested behavior and material risks
to existing shared tests, content validation and representative journeys.
Reuse applicable evidence; add focused tests only for changed behavior or a
real regression not already covered. Do not create tests merely for each
item, feature name, constant, trivial accessor or duplicate example.

Before scheduling repeated checks, identify changed behavior and matching
evidence. Use focused tests during iteration; restoring only ignored
scenarios does not itself require a test rerun. Respect explicit requester
limits and report any required verification they leave unexecuted.

Run safe, useful checks even if another check is blocked. In one review,
separate concrete defects and unmet required acceptance or safety checks from
optional coverage, unreachable scenarios and polish. Cite the applicable
requirement and impact for each blocker. Record nonblocking gaps as follow-up
tasks with an owner or planned story and a trigger; do not mark unexecuted
checks passed. Batch any necessary scope reconciliation rather than adding
successive review gates for equivalent content.

This does not waive explicitly requested outcomes, applicable independent
review, required full-suite verification or current-increment safety. Reconcile
conflicting approved acceptance requirements through the existing review
process before changing them.

## Performance measurement

Do not introduce numeric latency, throughput or resource budgets during
prototyping unless the requester explicitly adopts them. A measured baseline is
descriptive evidence, not an acceptance threshold.

When a performance investigation is selected, record the operation and
representative workload, data/content state, environment, measurement method
and results so another run can be compared meaningfully. Treat startup,
teardown and fixture construction as part of the test or operation only when
that is the behavior being measured. Future targets require an explicit
decision based on the collected evidence.

The target observability design spans frontend operations, API requests,
application/domain work and database operations. Instrumentation is separate
implementation work; this policy does not claim that these signals are
available in the current prototype.

## Application-build compatibility

Until the first product release, feature work does not need to preserve
compatibility with Characters persisted by older pre-release application
builds. A feature is not required to load, reopen, edit, advance, or migrate
those saves, and no build marker or detector is required. Do not add a
cross-build data migration solely to support earlier pre-release saves.

This does not waive acceptance criteria for the current integrated snapshot.
Verify required Character creation, edits, persistence, close/reopen,
calculations, and complete user journeys against current-increment data.
Preserve applicable ownership, revision, atomicity, replay, concurrency, and
failure-boundary guarantees. Use valid fixtures created for the current
increment rather than treating older-build fixture support as a prerequisite.

The requester-approved architecture reset in
[ADR 0001](../adr/0001-typed-ruleset-data-and-composable-character-domain.md)
may replace current pre-release build data and content contracts without
migration. This does not authorize a reset during documentation work or an
unscoped destructive operation. Before executing a reset, the assigned plan
must identify the affected data, its recovery/backup treatment and validation.
Outside that scoped reset, this policy does not authorize deleting, resetting,
overwriting, or silently changing saved data. If older data fails existing
parsing, validation, or operation contracts, follow the existing visible
failure behavior; do not report a successful load or migration. No new
behavior for detecting every older-build save is implied.

## Content and schema compatibility

Until the first product release, F05-F20 do not require upgrading older
pre-release saved-data shapes, content pins or identities, database schemas,
or supporting older API clients and payloads. In particular, updating a
Character from an older content pin is not a prototype feature prerequisite.
Future content-update and release-upgrade behavior remains a target to be
specified under the release contract, not an acceptance gate for a prototype
slice. A requester can explicitly add a bounded compatibility outcome to a
later request; review that change separately.

Current-increment creation, persistence, reopen, edits, ownership and recovery
remain required. Content pins used by the current increment must resolve
against their specified content; missing or invalid content is an explicit
failure, not silent repinning. Do not silently overwrite, delete or reset
existing data to bypass unsupported compatibility. A reset requires its
separately scoped plan and recovery treatment above. When an unsupported older
database is encountered, fail visibly without mutating its data or resetting
it automatically. Current API behavior and database schemas must work for the
current increment; forward schema changes needed by that increment may use
the established EF mappings and migration layout. Replacing an implementation,
such as moving an endpoint to Minimal APIs, is not a data-compatibility requirement.

## Release transition

Before the first product release, establish the supported application upgrade
path, saved-Character compatibility and recovery expectations in an
independently reviewed release contract. Update the authoritative
specifications and implementation guidance to point to that contract, then
remove this temporary document and its links.
