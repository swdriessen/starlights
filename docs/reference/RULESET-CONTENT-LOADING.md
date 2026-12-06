# Ruleset content-loading reference

## Contents

- [Source rules](#source-rules)
- [Shared pack contract](#shared-pack-contract)
- [Discovery and interpretation](#discovery-and-interpretation)
- [Registration](#registration)
- [Content bindings and lookup](#content-bindings-and-lookup)

## Source rules

Ruleset source PDFs are stored locally under `assets/rulesets/<Ruleset>/`.
Use them as independent rules evidence when defining or reviewing authored
content, mechanics and acceptance scenarios. Pack JSON and application
behavior are implementation inputs and outputs, not substitutes for the source
rules.

## Shared pack contract

`Starlights.RuleSets.Core` owns the shared `starlights-content/1` pack envelope:
required pack metadata, exact semantic-version validation, common Element
identity, ordinal duplicate detection, and the one-registered-Ruleset-per-pack
invariant. Its reader retains cloned JSON declarations and indexes Elements by
their exact stable IDs. Ruleset identifiers are resolved case-insensitively to
the registered canonical identifier; Element IDs remain ordinal and
case-sensitive.

## Discovery and interpretation

The Character catalog uses this common reader and retains the declarations
without interpreting their mechanics. Its profile preserves unrecognized
root and Element fields, but keeps Character-specific eligibility policy such
as requiring a `rules` array on Character Elements. Discovery is not evidence
that every declaration is supported by its owner.

Ruleset interpretation starts from the same common document. Before typed
interpretation, Core's strict envelope profile rejects unknown root and
top-level Element fields. The owning Ruleset then handles the nested
declarations it explicitly registers and rejects unsupported kinds, invalid
properties, incompatible multiplicity, and bad references. For example,
DND5E5 owns its ability, property and sheet-value parsers. Core's registered
[Grant, Selection and Statistic slices](../ruleset/README.md#generic-rule-slices)
parse shared Rule structure when strict interpretation requests it; DND5E5
maps those typed definitions into its existing Rule model and validates their
mechanics. Common reading still retains unevaluated Rules. Core does not
know D&D mechanics. TEST owns an inert marker declaration for isolated test
coverage and is not a playable Ruleset.

## Registration

Each Ruleset interpreter is exposed as both its Core registration identity and
its closed `IRulesetContentInterpreter<TResult>` service, backed by the same
singleton. The Characters composition verifies that exactly one typed
interpreter matches each Core registration and `CharacterRulesets` initializer
before constructing the catalog. The pairing is closed to identity-only
implementations and checked against the host's actual closed typed services.
Missing, duplicate, or mismatched registrations fail during startup; no
default or registration-order fallback is used.

## Content bindings and lookup

Characters adapts the shared pack ID, exact version, and selected Character
Element ID to `CharacterContentBinding`. New catalog options are ordered by
SemVer precedence, with an ordinal exact-string tie-break when build metadata
does not affect precedence. The exact selected version remains part of the
binding and exact-pack lookup. Saved Character state and supported mechanics
remain bound to an available exact version even when a newer option is shown;
they are never redirected to that newer version.

`ContentElementIndex<T>` remains the public ordinal snapshot used for Core
Element identities and DND5E5's typed Element lookup. Its builder rejects exact
duplicate IDs; case-only differences remain distinct.
