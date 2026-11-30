# Pre-release Character compatibility

**Status:** Temporary development guidance. Replace it with an independently
reviewed release compatibility contract before the first product release, then
remove this document and its guidance links.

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

This guidance does not authorize deleting, resetting, overwriting, or silently
changing saved data. If older data fails existing parsing, validation, or
operation contracts, follow the existing visible failure behavior; do not
report a successful load or migration. No new behavior for detecting every
older-build save is implied.

## Keep other compatibility contracts separate

An application build and a pinned Ruleset/content version are different
concerns. This guidance does not waive explicit content-pin migration
requirements, permit silent repinning, or change immutable content-resource
rules. Preserve any specified migration between content pins independently of
the application build that created the Character.

This guidance also does not waive independently applicable API/schema
compatibility requirements, strict-older-client rollout constraints, or
feature-specific regression criteria. If a feature request explicitly adds a
cross-build compatibility outcome, specify and review that outcome separately.

## Release transition

Before the first product release, establish the supported application upgrade
path, saved-Character compatibility and recovery expectations in an
independently reviewed release contract. Update the authoritative
specifications and implementation guidance to point to that contract, then
remove this temporary document and its links.
