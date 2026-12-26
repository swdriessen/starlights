# Content Element implementation

This document describes how the current code realizes the Element boundary
described in the [Content Element anatomy](./README.md), and the intended
restructuring direction. It records verified current behavior and a target
direction; it is not itself authorization to change the serialized format.

## Contents

- [Current implementation](#current-implementation)
- [Shared Rule slices](#shared-rule-slices)
- [Defining a component slice](#defining-a-component-slice)
- [Target direction](#target-direction)

## Current implementation

The current implementation follows the generic/Ruleset boundary in two steps:

- [`ContentPackReader`](../../src/modules/rulesets/Modules.Rulesets/Content/ContentPackReader.cs)
  reads common pack and Element identity into
  [`ContentElementDocument`](../../src/modules/rulesets/Modules.Rulesets/Content/ContentElementDocument.cs).
  Optional composable parts are parsed by registered
  [`IContentElementComponentReader`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/IContentElementComponentReader.cs)
  implementations into
  [`IContentElementComponent`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/IContentElementComponent.cs)
  values on the Element; the description is the first such slice
  ([`ContentDescriptionComponent`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/Description/ContentDescriptionComponent.cs)).
  Hosts add extension readers by registering
  [`ContentElementComponentReaders`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/ContentElementComponentReaders.cs);
  the built-in common readers always remain active.
- The D&D 5e5 interpreter creates
  [`ContentElement`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentElement.cs)
  and interprets its typed properties through `IElementProperty`.

Top-level component readers registered through this seam affect the common envelope
for all Rulesets' packs globally: a registered field becomes recognized in
every pack the configured reader loads. Ruleset-scoped reader applicability
is explicit future design and is required before any Ruleset-specific
top-level component reader is registered.

Named properties have a separate owner-scoped path:

- [`IRulesetContentPropertyRegistration`](../../src/modules/rulesets/Modules.Rulesets/Content/IRulesetContentPropertyRegistration.cs)
  supplies readers for keys inside an Element's `properties` object.
- [`RulesetContentRegistry`](../../src/modules/rulesets/Modules.Rulesets/Content/RulesetContentRegistry.cs)
  snapshots these claims per Ruleset and rejects
  blank or duplicate names within that owner.
- `ContentPackReader` dispatches object values only to the selected owner's
  registered readers. An unsupported key is a reading error, not a fallback
  to another Ruleset's parser.
- DND5E5 registers
  [`SpellDefinitionReader`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellDefinitionReader.cs)
  for `properties.spell`. The parsed
  [`SpellDefinitionComponent`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellDefinitionComponent.cs)
  remains on the common document and is retained in the interpreted Element.
  Interpretation verifies that a matching parsed component exists and that
  it belongs to a spell Element.
- Legacy array-shaped `properties` declarations remain unevaluated by Core
  and retain their existing Ruleset-owned parsing and validation. No bundled
  pack bytes or content bindings change.

The spell slice reads structural definition data only. It does not validate
all D&D spell semantics or implement spell access, learning, preparation,
casting or sheet presentation. See the
[spell anatomy](./README.md#10-a-spell) for its supported fields and
[SpellDefinitionTests](../../src/rulesets/Starlights.RuleSets.DND5E5.Tests/Content/Spells/SpellDefinitionTests.cs)
for the DND-owned verification.

The current implementation is a working content-loading slice, not the final
type layout:

- The compiled Rulesets module owns common parsing, `ContentElementDocument`
  and the composable content-component seam. Its assembly and namespaces
  retain the `Starlights.RuleSets.Core` identity.
- D&D 5e5 currently owns the validated `ContentElement` record and all
  `IElementProperty` implementations.
- The type name and namespace of the validated model are currently
  D&D-specific.
- Spell definition parsing and typed retention are supported; spell gameplay
  and broader interpretation remain outside this slice.

See the [Ruleset content-loading reference](../reference/RULESET-CONTENT-LOADING.md)
for the implemented pipeline.

## Shared Rule slices

The Rulesets module owns the shared Grant, Selection and Statistic definition slices under
[`Content/Rules`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules).
Their data records derive from
[`ContentRuleDefinition`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/ContentRuleDefinition.cs),
which retains only identity and cloned unevaluated Requirement data.
`Kind` is discriminator metadata; `SelectionRuleDefinition` alone carries
the number of answers in `Count`. Grant and Statistic readers reject a
declared `count` field.
Each slice implements
[`IContentRuleReader`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/IContentRuleReader.cs).
[`ContentRuleReaders`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/ContentRuleReaders.cs)
registers the built-in readers plus extensions, dispatches by exact `kind`
and snapshots the ordered result in
[`ContentRulesComponent`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/ContentRulesComponent.cs).

Rule parsing is explicitly requested at strict interpretation, rather than
added to common catalog loading. `ContentPackReader` and
`ContentElementDocument` therefore keep their existing unevaluated-Rule
behavior; unsupported nested declarations remain discoverable until their
interpreter validates them.

DND5E5 `ContentPack` reads the shared component and maps its definitions into
the DND5E5 `ContentRule` projection, which no longer has a shared Count.
Its
[`SelectionContentRule`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/SelectionContentRule.cs)
subtype alone carries Count. Selection callers consume that type explicitly,
including progression clones, generated proficiency choices and API decision
summaries. DND5E5 owns the 1..20 Selection count bound, allowed Statistic subject
and operation, expression parsing, armor-condition interpretation,
Requirement translation and all reference, cycle and evaluation checks.
Only the dedicated
[`ContentRuleReadException`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/ContentRuleReadException.cs)
is translated to the existing DND invalid-declaration error, retaining the
original exception as its cause.

See [the Rule anatomy and slice tests](./README.md#generic-rule-slices).
New generic Rule readers can register without editing Core dispatch; a
Ruleset still needs explicit interpretation before a new Rule kind is
mechanically supported. Moving Requirement contracts, expression evaluation
or the remaining validated Element model is separate work.

## Defining a component slice

Use the [standard definition pattern](./README.md#definition-pattern) when
extending Element definitions. A slice groups the typed component, its
reader and structural validation, registration and focused tests:

1. Define an `IContentElementComponent` implementation containing only the
   slice's data. The generic document carries it through `Components` and
   `GetComponent<T>()`; optional fields do not expand the base model.
2. Implement `IContentElementComponentReader` for its serialized field or
   named property. The reader accepts that value, returns its typed
   component, and reports malformed declarations explicitly.
3. For a shared top-level part, use the common component-reader registration
   path. For a Ruleset-specific part, expose its reader through that owner's
   `IRulesetContentPropertyRegistration.PropertyReaders`; `FieldName`
   identifies the key in `properties`. Do not register game-specific
   contracts globally.
4. Keep interpretation and applicability validation in the owning Ruleset.
   The spell slice also implements DND5E5's `IElementProperty` to retain the
   component in its interpreted model; that interface is not a Core contract.
5. Put shared parsing tests in `Modules.Rulesets.Tests`, and
   Ruleset-specific tests in that Ruleset's test project, such as
   `Starlights.RuleSets.DND5E5.Tests`. Load demo JSON through the registered
   reader and assert the component under test, not unrelated Element fields.
   Content-loading unit tests do not belong in Character module tests.

The description, shared Rule and spell slices are the reference implementations. Further
slices can use these extension points without adding parsing cases to Core.
This pattern does not authorize moving existing inline fields, changing
existing property schemas or bypassing the architecture review gate.

## Target direction

The intended refactoring direction is:

1. Move the validated generic Element contract into Core.
2. Keep generic identity, descriptions, rules and property declarations in
   that contract.
3. Keep property definitions, property validation and mechanic interpretation
   in the owning Ruleset module.
4. Make the parser generic and make the Ruleset interpreter explicit.
5. Keep D&D content names such as `hitDie`, weapon profiles and spell
   definitions out of the generic Element type.

The composable content-component seam delivers the generic-parser part of
this direction for optional common Element fields and Ruleset-scoped named
properties. The validated generic Element contract and Ruleset scoping for
top-level component readers remain open.

This restructuring is not complete. Shared-contract and module-dependency
changes require independent architecture review before implementation, per
the [architecture standard](../standards/ARCHITECTURE.md).
