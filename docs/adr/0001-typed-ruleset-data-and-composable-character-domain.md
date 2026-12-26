# Typed Ruleset data and composable Character domain

**Status:** accepted

Starlights will keep a versioned common content envelope and reader while each Ruleset owns the typed declarations, validation and behavior for its mechanics. The Character domain will be composed from explicitly typed parts with clear ownership and invariants, not a D&D-shaped shared model or an untyped property bag. D&D 5e5 is the first design basis; portability beyond it remains unverified until another Ruleset is deliberately assessed.

## Consequences

- Content remains declarative data. Trusted application code supplies behavior and rejects unsupported required declarations explicitly.
- Name behavior code for its responsibility and data contracts for the facts they carry; a content-defined class does not by itself require a matching implementation type.
- During development, one current Ruleset/content schema is authoritative. A schema change updates repository-owned packs, presets and tests together; no compatibility reader, upcaster or alias is retained solely for an obsolete pre-release shape. Define the supported format version and migration policy for release separately.
- The exact JSON schema, extension registration shape and Character part serialization remain design work. This decision does not claim that the current implementation satisfies it.
- The current pre-release persisted build data and content schema may be reset as part of the approved refactor. This does not change exact content identity/version requirements for bindings that remain. The decision does not itself perform or authorize an unscoped destructive operation; any reset requires a separately scoped execution plan.
- Keep the official SRD pack separate from a DND5E5-owned test/homebrew pack. Behavior tests may combine them when the content contracts permit it; test declarations do not pollute official SRD content.
- Before replacing existing implementation, record which behaviors and concepts to keep, redesign or remove, using approved requirements, tests and persistence behavior as evidence.
