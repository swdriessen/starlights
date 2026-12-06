# Content Element Anatomy

This document describes the shared content-loading boundary for Starlights.
The examples in this document are written for people authoring content by hand.
They describe the definition pattern for a generic **Element** and show where a
Ruleset-specific interpretation belongs.

An Element is a reusable building block of content. It can represent a class,
feature, weapon, spell, item, ability, or another concept defined by a
Ruleset. The Element itself is not a D&D type.

For how the current code realizes this boundary and the intended
restructuring direction, see the
[implementation notes](./IMPLEMENTATION.md).

## Contents

- [The important boundary](#the-important-boundary)
- [Definition pattern](#definition-pattern)
- [1. The minimum Element](#1-the-minimum-element)
  - [What each field means](#what-each-field-means)
- [2. Add a description](#2-add-a-description)
  - [Where description lives in code](#where-description-lives-in-code)
- [3. Add a rule](#3-add-a-rule)
  - [Rule authoring checklist](#rule-authoring-checklist)
  - [Generic Rule slices](#generic-rule-slices)
- [4. Add a requirement](#4-add-a-requirement)
- [5. Add a named, Ruleset-specific property](#5-add-a-named-ruleset-specific-property)
- [6. Add sheet presentation](#6-add-sheet-presentation)
- [7. A weapon Element](#7-a-weapon-element)
- [8. A magic item](#8-a-magic-item)
- [9. A mundane item](#9-a-mundane-item)
- [10. A spell](#10-a-spell)
  - [Spell definition slice](#spell-definition-slice)
- [11. What belongs where](#11-what-belongs-where)

## The important boundary

An Element has two layers:

1. **Generic structure**: stable identity, display metadata, description,
   references and declarative rules.
2. **Ruleset interpretation**: the meaning of typed properties and rules for a
   selected Ruleset.

The generic reader should validate the first layer without needing to
understand D&D. A registered Ruleset interpreter validates and interprets the
second layer. A property such as a class's hit die can therefore be a named
property understood by D&D, while the mechanism for carrying named properties
remains generic.

How the current code realizes this boundary, including which types are
currently D&D-specific, is recorded in the
[implementation notes](./IMPLEMENTATION.md).

## Definition pattern

The [composable Element contract](../specifications/CONTENT-AND-COMPUTATION.md#composable-element-properties)
defines the standard for new Element components:

1. Start with the [minimum generic Element](#1-the-minimum-element).
   A spell, weapon or class does not need its own generic base type.
2. Add only the optional parts the definition needs. A shared part such as
   [description](#2-add-a-description) is parsed into a separate component,
   not a dedicated member of the generic Element model.
3. Put new Ruleset-specific definition parts in the `properties` object.
   The key names the registered contract; its object value holds that part's
   fields. For example, [`properties.spell`](#10-a-spell) contains the spell
   definition. An inner `kind` discriminator is not needed for this shape.
4. Use contracts registered by the Element's Ruleset. Core routes each value
   to its reader and attaches the returned component; the Ruleset determines
   its game meaning and whether it applies to this Element. Unsupported
   property names are errors, not arbitrary metadata.
5. Keep effects and decisions in supported [Rules](#3-add-a-rule), rather
   than implying them from a property's name or descriptive text.

Adding a new kind of optional data means adding and registering a focused
component slice, not adding game-specific cases to the generic reader.
See [defining a component slice](./IMPLEMENTATION.md#defining-a-component-slice)
for the code and test ownership.

The class and item examples below retain older array-shaped property
declarations to explain those existing shapes. They are not the pattern for
new property contracts. No class, weapon or item object schema is implied
until its named-property slice is defined and registered; the spell example
shows the supported named-object pattern.

## 1. The minimum Element

Start with the smallest useful Element:

```json
{
  "id": "example:feature:steady-hand",
  "name": "Steady Hand",
  "type": "feature",
  "ruleset": "DND5E5",
  "rules": []
}
```

### What each field means

- `id`: A stable identity within the content ecosystem. It is used by
  references and choices; it is not a display label.
- `name`: The name shown to people.
- `type`: A content-defined category such as `class`, `feature`, `item` or
  `spell`. The generic layer does not infer mechanics from this label.
- `ruleset`: The registered Ruleset that owns the interpretation.
- `rules`: The Element's declarative rules. An Element may have no rules.

The generic parser should reject missing required fields, malformed values and
duplicate Element identities. It should retain the original declaration so
the Ruleset interpreter can validate supported declarations without the
generic parser silently discarding them.

## 2. Add a description

Descriptions are authored explanatory content. They do not execute mechanics.

```json
{
  "id": "example:feature:steady-hand",
  "name": "Steady Hand",
  "type": "feature",
  "ruleset": "DND5E5",
  "description": "Your careful training helps you keep your balance.",
  "rules": []
}
```

Use `description` for the full text shown in a detail or building view. A
short sheet reminder is a separate presentation concern; do not make a
description imply a bonus or other rule.

### Where description lives in code

The description is a worked example of the generic/Ruleset split. These are
the code files that currently read, interpret, evaluate and present it.

**Generic reading (Core):**

- [`ContentPackReader`](../../src/rulesets/Starlights.RuleSets.Core/Content/ContentPackReader.cs)
  no longer reads `description` directly: it loops the registered component
  readers over each raw Element and attaches matching components.
- [`ContentDescriptionComponentReader`](../../src/rulesets/Starlights.RuleSets.Core/Content/Components/ContentDescriptionComponentReader.cs)
  is the description slice's reader: it claims the `description` field and
  parses it into a
  [`ContentDescriptionComponent`](../../src/rulesets/Starlights.RuleSets.Core/Content/Components/ContentDescriptionComponent.cs).
- [`IContentElementComponentReader`](../../src/rulesets/Starlights.RuleSets.Core/Content/Components/IContentElementComponentReader.cs)
  and
  [`IContentElementComponent`](../../src/rulesets/Starlights.RuleSets.Core/Content/Components/IContentElementComponent.cs)
  are the generic contracts; new component slices register through
  [`ContentElementComponentReaders`](../../src/rulesets/Starlights.RuleSets.Core/Content/Components/ContentElementComponentReaders.cs)
  without changing Core.
- [`ContentElementDocument`](../../src/rulesets/Starlights.RuleSets.Core/Content/ContentElementDocument.cs)
  carries the parsed components and exposes them through `GetComponent<T>()`.
- [`ContentPackDocument`](../../src/rulesets/Starlights.RuleSets.Core/Content/ContentPackDocument.cs)
  validates the envelope against its base fields plus the registered
  component fields.

**Ruleset interpretation (D&D 5e5):**

- [`ContentPack`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPack.cs)
  copies the common description into the validated Element and validates its
  text, including `{{placeholder}}` syntax, through `ValidateText`.
- [`ContentElement`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentElement.cs)
  exposes the validated `Description`.
- [`SheetEntry`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/SheetEntry.cs)
  carries the separate concise sheet-entry description, distinct from the
  full Element description.

**Evaluation and presentation (D&D 5e5):**

- [`BuildRules`](../../src/rulesets/Starlights.RuleSets.DND5E5/Building/BuildRules.cs)
  resolves `{{placeholder}}` values in sheet-entry descriptions during
  evaluation.
- [`CharacterOptionOfferView`](../../src/rulesets/Starlights.RuleSets.DND5E5/Building/CharacterOptionOfferView.cs)
  carries the description of an offered Rule Element.
- [`DndCharacterBuildSnapshotProjector`](../../src/rulesets/Starlights.RuleSets.DND5E5.Endpoints/Building/DndCharacterBuildSnapshotProjector.cs)
  projects candidate, offer and sheet-entry descriptions into API responses.

**Frontend rendering:**

- [`guided-build-stage.tsx`](../../src/frontend/apps/builder-app/src/features/characters/guided-build-stage.tsx)
  renders offer, candidate and sheet-entry descriptions during building.
- [`character-overview-page.tsx`](../../src/frontend/apps/builder-app/src/features/characters/character-overview-page.tsx)
  renders sheet-entry descriptions on the Character overview.

**Unit tests for these parts:**

- [`DescriptionTests`](../../src/rulesets/Starlights.RuleSets.Core.Tests/Content/DescriptionTests.cs)
  covers the description slice in isolation: parsing a demo pack string into
  a description component, the omitted case and the invalid-value case,
  without any Ruleset or module dependencies.
- [`ComponentRegistrationTests`](../../src/rulesets/Starlights.RuleSets.Core.Tests/Content/ComponentRegistrationTests.cs)
  covers the extension seam: registering a test-only component reader
  without Core changes, envelope acceptance and rejection, reserved and
  duplicate field claims, and default host composition.
  New generic parsing tests belong in `Starlights.RuleSets.Core.Tests`.
- [`ContentLoadingTests`](../../src/modules/characters/Modules.Characters.Tests/Characters/ContentLoadingTests.cs)
  covers the generic reader: common metadata validation and retaining
  unknown declarations for the interpreter. These tests currently live in
  the Characters module tests; migrating them to
  `Starlights.RuleSets.Core.Tests` is part of the restructuring direction.
- [`ContentDeclarationTests`](../../src/modules/characters/Modules.Characters.Tests/Characters/ContentDeclarationTests.cs)
  covers D&D interpretation of authored fixtures, including Elements with
  descriptions and rejected invalid declarations.
- [`BuildEvaluationTests`](../../src/modules/characters/Modules.Characters.Tests/Characters/BuildEvaluationTests.cs)
  covers evaluation, including sheet values and `{{placeholder}}` resolution
  in sheet-facing text.

The restructuring observation: the generic read side now owns description
parsing as a registered component slice. The remaining D&D-owned steps are
interpretation-time text validation and presentation projection; a generic
validated Element in Core could take over text validation, leaving only
presentation projection in the Ruleset module.

## 3. Add a rule

Rules describe what an Element contributes or offers. A rule has its own stable
identity and a supported kind.

```json
{
  "id": "example:feature:steady-hand",
  "name": "Steady Hand",
  "type": "feature",
  "ruleset": "DND5E5",
  "rules": [
    {
      "id": "increase-dexterity",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "dexterity.score"
      },
      "operation": "increase",
      "value": 1
    }
  ]
}
```

### Rule authoring checklist

1. Give the rule a stable Element-local `id`.
2. Choose a `kind` supported by the owning Ruleset.
3. Identify the `target` explicitly.
4. Choose an operation supported for that target.
5. Supply a typed or calculated `value` when the operation needs one.
6. Add a structured `requirement` when the rule is conditional.

The generic model carries a rule declaration and stable identity. The
Ruleset decides whether a rule kind, target, operation and value are valid and
how they affect a Character. Rule order is not an implicit priority system.

### Generic Rule slices

`grant`, `selection` and `statistic` are shared definition contracts, each
with a Core-owned model, reader and focused test file:

| Kind | Definition | Reader | Tests |
| --- | --- | --- | --- |
| `grant` | [GrantRuleDefinition](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/Grant/GrantRuleDefinition.cs) | [GrantRuleReader](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/Grant/GrantRuleReader.cs) | [GrantRuleTests](../../src/rulesets/Starlights.RuleSets.Core.Tests/Content/Rules/Grant/GrantRuleTests.cs) |
| `selection` | [SelectionRuleDefinition](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/Selection/SelectionRuleDefinition.cs) | [SelectionRuleReader](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/Selection/SelectionRuleReader.cs) | [SelectionRuleTests](../../src/rulesets/Starlights.RuleSets.Core.Tests/Content/Rules/Selection/SelectionRuleTests.cs) |
| `statistic` | [StatisticRuleDefinition](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/Statistic/StatisticRuleDefinition.cs) | [StatisticRuleReader](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/Statistic/StatisticRuleReader.cs) | [StatisticRuleTests](../../src/rulesets/Starlights.RuleSets.Core.Tests/Content/Rules/Statistic/StatisticRuleTests.cs) |

- A Grant names an exact Element `target`; parsing does not resolve or
  apply that reference.
- A Selection provides `options.type` or a nonempty `options.ids` list,
  not both. Exact identity selectors retain their authored order and casing.
- A Statistic names a `target.subject`, `target.statistic`, `operation`
  and numeric-or-text `value`. Parsing retains these declarations without
  assigning game meaning to the subject, operation or formula.
- All three share only local `id` and optional unevaluated `requirement`
  as definition data. `kind` identifies the registered reader.
- Only Selection carries `count` (default 1), the number of answers.
  Grant and Statistic declarations must not contain `count`; strict Rule
  reading rejects that field. A Grant applies its target once, and a
  Statistic contributes its declared value rather than repeating by count.
  Selection count bounds and Requirement interpretation belong to the
  consuming Ruleset.

[`ContentRuleReaders`](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/ContentRuleReaders.cs)
dispatches through registered
[`IContentRuleReader`](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/IContentRuleReader.cs)
implementations and returns a
[`ContentRulesComponent`](../../src/rulesets/Starlights.RuleSets.Core/Content/Rules/ContentRulesComponent.cs).
It rejects unsupported kinds and duplicate local Rule IDs. Extensions are
additive; they do not replace the built-in readers. The registration and
deferred-validation behavior is covered by
[`RuleRegistrationTests`](../../src/rulesets/Starlights.RuleSets.Core.Tests/Content/Rules/RuleRegistrationTests.cs).

Common pack reading still retains unevaluated Rules. A strict interpreter
explicitly calls `ContentRuleReaders.Read(elementDocument)`; Rules are not
automatically attached to the common document during catalog loading.
DND5E5 consumes the typed component and retains its existing Selection count limit,
`character` / `increase` Statistic restrictions, numeric-expression grammar,
armor condition and prerequisite interpretation. See
[`RuleInterpretationTests`](../../src/rulesets/Starlights.RuleSets.DND5E5.Tests/Content/Rules/RuleInterpretationTests.cs).
This extraction does not add new mechanics, Rule kinds, groups or
Requirement variants.

## 4. Add a requirement

A requirement limits the scope of the declaration that contains it. It should
be expressed as structured data rather than embedded in prose.

```json
{
  "id": "example:feature:steady-hand",
  "name": "Steady Hand",
  "type": "feature",
  "ruleset": "DND5E5",
  "rules": [
    {
      "id": "increase-dexterity",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "dexterity.score"
      },
      "operation": "increase",
      "value": 1,
      "requirement": {
        "subject": "character",
        "statistic": "dexterity.score",
        "atLeast": 14
      }
    }
  ]
}
```

The requirement vocabulary is shared where the meaning is shared. A Ruleset
may add a typed requirement only through an explicit supported contract; the
generic parser must not guess its meaning from a field name.

## 5. Add a named, Ruleset-specific property

Properties carry structured content that is not itself a universal rule. The
property container is generic; the property's name, fields and interpretation
belong to a Ruleset.

The [spell example](#10-a-spell) shows the named-object pattern for new
contracts. For comparison, an older D&D class-progression declaration carries
a hit die in an array-shaped property:

```json
{
  "id": "example:class:guardian",
  "name": "Guardian",
  "type": "class",
  "ruleset": "DND5E5",
  "properties": [
    {
      "kind": "class-progression",
      "hitDie": 10
    }
  ],
  "rules": []
}
```

This does **not** make `hitDie` a generic Element field. The generic layer
should provide a way to retain and identify typed property declarations. The
D&D interpreter should decide:

- whether `class-progression` is supported;
- whether `hitDie: 10` is valid;
- what other class-progression fields are required; and
- how the property participates in D&D advancement.

Use a property when the data is a reusable structured part of a definition.
Use a Rule when the declaration contributes an effect or offers a decision.

## 6. Add sheet presentation

An Element may provide concise entries for a Character Sheet. These entries
are reminders and presentation values; they do not execute rules.

```json
{
  "id": "example:feature:steady-hand",
  "name": "Steady Hand",
  "type": "feature",
  "ruleset": "DND5E5",
  "sheet": {
    "values": {
      "bonus": 1
    },
    "entries": [
      {
        "id": "steady-hand-reminder",
        "name": "Steady Hand",
        "description": "Dexterity increase: +{{bonus}}."
      }
    ]
  },
  "rules": [
    {
      "id": "increase-dexterity",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "dexterity.score"
      },
      "operation": "increase",
      "value": 1
    }
  ]
}
```

Keep the mechanical contribution in `rules`. Keep the reminder in `sheet`.
The same Element can have several entries, and entries belong to the
Element occurrence when the Element is applied to a Character.

## 7. A weapon Element

A weapon is still an Element. Its generic part is the identity, name,
description, properties and rules. Its weapon profile is a Ruleset-specific
property.

```json
{
  "id": "example:item:longbow",
  "name": "Longbow",
  "type": "item",
  "ruleset": "DND5E5",
  "description": "A ranged weapon made for accurate shots at a distance.",
  "properties": [
    {
      "kind": "weapon-profile",
      "uses": [
        {
          "id": "ranged",
          "classification": "ranged",
          "damage": "1d8",
          "damageType": "piercing",
          "range": {
            "normal": 150,
            "long": 600
          },
          "requiresAmmunition": true
        }
      ]
    }
  ],
  "rules": []
}
```

The profile describes what the item is and which uses are available. It does
not mean that a Character owns, equips or attacks with the weapon. Possession,
equipment allocation and attack execution are Character concerns.

## 8. A magic item

A magic item uses the same Element structure as any other item. A magical
property can declare requirements and rules, while the item's identity remains
generic.

```json
{
  "id": "example:item:ember-ring",
  "name": "Ember Ring",
  "type": "item",
  "ruleset": "DND5E5",
  "properties": [
    {
      "kind": "magic-item",
      "rarity": "uncommon",
      "requiresAttunement": true
    }
  ],
  "rules": [
    {
      "id": "ember-resistance",
      "kind": "defense",
      "target": {
        "subject": "character",
        "defense": "fire"
      },
      "operation": "grant"
    }
  ]
}
```

Attunement is not implied by the property alone. The Ruleset interprets the
requirement and determines whether the rule is active for a particular owned
and attuned item.

## 9. A mundane item

A mundane item does not need a special “mundane” base class. If it has no
special mechanics, its definition can remain small:

```json
{
  "id": "example:item:rope",
  "name": "Rope",
  "type": "item",
  "ruleset": "DND5E5",
  "description": "A length of strong rope.",
  "properties": [
    {
      "kind": "equipment",
      "weight": 10
    }
  ],
  "rules": []
}
```

The `equipment` property is an example of a typed property, not a promise that
every Ruleset uses weight or equipment categories. A mundane item can also
have no properties if its name and description are sufficient for the
supported content slice.

## 10. A spell

The generic Element carries a named `spell` property whose object is parsed
by the registered DND5E5 Ruleset:

```json
{
  "id": "example:spell:ember-bolt",
  "name": "Ember Bolt",
  "type": "spell",
  "ruleset": "DND5E5",
  "properties": {
    "spell": {
      "level": 1,
      "school": "evocation",
      "castingTime": "action",
      "range": "120 feet",
      "duration": "instantaneous",
      "components": {
        "verbal": true,
        "somatic": true
      }
    }
  },
  "rules": []
}
```

The object key identifies the property contract; no inner `kind` is needed.
Required fields are `level`, `school`, `castingTime`, `range`, and
`components.verbal` / `components.somatic`. Level is parsed as a nonnegative
integer; the other first-level fields are nonblank authored strings.
Optional fields are `duration`, `components.material` (nonblank material
description), `ritual`, and `concentration`. Omitted text stays absent;
omitted flags are false. Unknown fields and invalid types are errors.

This is a bounded definition-data slice, not complete D&D spell validation.
School labels and casting-time/range/duration strings are not converted into
mechanics. Material cost and consumption contracts, spell access, learning,
preparation, matching, sheet projection and casting are outside this slice.
The example is synthetic, not a verified game spell.

### Spell definition slice

- [`SpellDefinitionComponent`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellDefinitionComponent.cs)
  carries the typed definition; its
  [`SpellComponents`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellComponents.cs)
  value contains verbal, somatic and material declarations.
- [`SpellDefinitionReader`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellDefinitionReader.cs)
  owns parsing and structural validation of `properties.spell`.
- [`ContentPackInterpreter`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPackInterpreter.cs)
  registers that reader through the Ruleset-neutral
  [`IRulesetContentPropertyRegistration`](../../src/rulesets/Starlights.RuleSets.Core/Content/IRulesetContentPropertyRegistration.cs)
  contract. Registering the DND5E5 interpreter makes its parser available
  automatically, only for that owner.
- [`ContentPackReader`](../../src/rulesets/Starlights.RuleSets.Core/Content/ContentPackReader.cs)
  dispatches named property values through the selected owner's registry;
  Core has no spell-specific parsing.
- [`ContentPack`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPack.cs)
  retains the parsed component in the interpreted Element and rejects spell
  properties attached to a non-spell Element.
- [`SpellDefinitionTests`](../../src/rulesets/Starlights.RuleSets.DND5E5.Tests/Content/Spells/SpellDefinitionTests.cs)
  loads demo JSON and checks only this slice: parsed spell data, absent and
  malformed declarations, owner isolation and interpretation.

Existing array-shaped properties in bundled packs remain supported unchanged.
Object-shaped properties use registered names and reject unsupported keys
during reading rather than retaining them for later interpretation.

## 11. What belongs where

| Concern | Generic Element | Ruleset interpreter | Character |
| --- | --- | --- | --- |
| Stable Element identity | Yes | Validates supported identity rules | References it |
| Name, type and description | Yes | May impose Ruleset constraints | Displays it |
| Rule declaration and local identity | Carries it | Validates and evaluates it | Receives its effects |
| Typed property envelope | Carries it | Defines and interprets property kinds | Uses resulting capabilities |
| Class hit die | No universal meaning | D&D class property | Stores resulting advancement facts |
| Weapon profile | No universal meaning | D&D weapon property | Owns possession and equipment state |
| Spell definition | No universal meaning | Ruleset spell property | Owns access, learning and preparation |
| Ownership, equipment and attunement | No | No | Yes |
| Player Choice and retained intent | No | Supplies eligibility and validation | Yes |

When adding a new concept, first ask whether it is:

1. a common Element field;
2. a reusable Rule;
3. a typed property interpreted by one or more Rulesets; or
4. a Character-owned fact or decision.

Do not add a D&D field to the generic Element merely because the first
content slice needs it. Conversely, do not hide a reusable mechanic in a
description or display name.
