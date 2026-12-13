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

## Example status

The DND5E5 content snippets below are excerpts from the bundled
[F05 1.3.0 pack](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/srd-5.2.1-f05-1.3.0.json),
unless a section explicitly links an older pack or a parser test. The DND5E5
interpreter validates the complete pack, its identity and cross-references;
an excerpt is not a standalone pack. Parser-specific declarations can also be
restricted to particular pack versions and Element identities.

The spell example is a structural parser-test fixture, not an asserted game
spell. If no current parser accepts a concept, this document says so instead
of supplying a proposed JSON shape.

## Contents

- [Reading map](#reading-map)
- [The important boundary](#the-important-boundary)
- [Definition pattern](#definition-pattern)
- [Shared anatomy](#1-the-minimum-element)
  - [The minimum Element](#1-the-minimum-element)
  - [Descriptions](#2-add-a-description)
  - [Rules](#3-add-a-rule)
  - [Requirements](#4-add-a-requirement)
  - [Named properties](#5-add-a-named-ruleset-specific-property)
  - [Sheet presentation](#6-add-sheet-presentation)
  - [Generic and Ruleset responsibilities](#11-what-belongs-where)
- [Character and build](#15-a-character-element)
  - [Character Element](#15-a-character-element)
  - [Standard ability generation](#30-standard-ability-generation)
  - [Ability Element](#14-an-ability-element)
  - [Saving throws](#saving-throws)
  - [Skill Element](#21-a-skill-element)
  - [Language Element](#20-a-language-element)
  - [Tool or gaming-set Element](#22-a-tool-or-gaming-set-element)
- [Character origins](#16-a-species-element)
  - [Species Element](#16-a-species-element)
  - [Size Element](#19-a-size-element)
  - [Background Element](#18-a-background-element)
  - [Ability-increase choices](#25-ability-increase-choices)
- [Classes and progression](#13-a-class-element)
  - [Class Element](#13-a-class-element)
  - [Subclass Element](#17-a-subclass-element)
  - [Current Fighter advancement implementation](#29-current-fighter-advancement-implementation)
  - [Fighting styles](#23-a-fighting-style-element)
  - [Features](#3-add-a-rule)
- [Feats and reusable benefits](#12-a-feat-element)
  - [Feat Element](#12-a-feat-element)
  - [Specialized feat properties](#27-specialized-feat-properties)
- [Items and equipment](#7-a-weapon-element)
  - [Weapon Element](#7-a-weapon-element)
  - [Magic item Element](#8-a-magic-item)
  - [Mundane item Element](#9-a-mundane-item)
  - [Mastery Element](#24-a-mastery-element)
  - [Equipment packages](#26-an-equipment-package)
  - [Specialized item properties](#28-specialized-item-properties)
- [Spells](#10-a-spell)

## Reading map

Use this map to follow content from Character state outward:

1. **Character and build**
   - [Character Element](#15-a-character-element)
   - [Standard ability generation](#30-standard-ability-generation)
   - [Ability Element](#14-an-ability-element)
   - [Saving throws](#saving-throws)
   - [Skill Element](#21-a-skill-element)
   - [Language Element](#20-a-language-element)
   - [Tool or gaming-set Element](#22-a-tool-or-gaming-set-element)
2. **Character origins**
   - [Species Element](#16-a-species-element)
   - [Size Element](#19-a-size-element)
   - [Background Element](#18-a-background-element)
   - [Ability-increase choices](#25-ability-increase-choices)
3. **Classes and progression**
   - [Class Element](#13-a-class-element)
   - [Subclass Element](#17-a-subclass-element)
   - [Current Fighter advancement implementation](#29-current-fighter-advancement-implementation)
   - [Fighting-style Element](#23-a-fighting-style-element)
   - Features and feats use ordinary [Rules](#3-add-a-rule)
4. **Feats and reusable benefits**
   - [Feat Element](#12-a-feat-element)
   - [Specialized feat properties](#27-specialized-feat-properties)
5. **Items and equipment**
   - [Weapon Element](#7-a-weapon-element)
   - [Magic item Element](#8-a-magic-item)
   - [Mundane item Element](#9-a-mundane-item)
   - [Mastery Element](#24-a-mastery-element)
   - [Equipment packages](#26-an-equipment-package)
   - [Specialized item properties](#28-specialized-item-properties)
6. **Spells**
   - [Spell Element](#10-a-spell)

## The important boundary

An Element has two layers:

1. **Generic structure**: stable identity, display metadata, description,
   references and declarative rules.
2. **Ruleset interpretation**: the meaning of typed properties and rules for a
   selected Ruleset.

The generic reader should validate the first layer without needing to
understand D&D. A registered Ruleset interpreter validates and interprets the
second layer. A class's hit die has no universal meaning; the current bounded
Fighter implementation carries it in the DND5E5 `fighter-advancement`
property. The named-property mechanism is generic, while the property and its
interpretation belong to the Ruleset.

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

The current DND5E5 parser still uses array-shaped declarations for several
existing typed properties, with pack-version and Element-identity gates.
Those are current implementation examples, not generic or future property
contracts. The spell example shows the registered named-object property
currently accepted by the DND5E5 interpreter.

## 1. The minimum Element

The bundled pack includes size Elements with no extra fields or mechanics:

```json
{
  "id": "srd521:size:medium",
  "name": "Medium",
  "type": "size",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": []
}
```

The common Element reader requires `id`, `name`, `type`, `ruleset` and `rules`.
It attaches fixed shared components for `description`, `rules`, Element-level
`requirement`, `sheet` and `sorting`. Extension component readers remain
additive and cannot replace those fixed readers. The Ruleset interpreter
validates additional fields, supported meanings and references.

### What the fields mean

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

The bundled pack includes a description used as a prerequisite reference; it
does not grant spellcasting.

```json
{
  "id": "srd521:feature:spellcasting",
  "name": "Spellcasting",
  "type": "feature",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "description": "A prerequisite reference; this definition does not grant spellcasting or spell access.",
  "rules": []
}
```

Core reads `description` through the fixed
`ContentDescriptionComponentReader`. It is descriptive text, not a Rule or
mechanical declaration.

### Where description lives in code

The description is a worked example of the generic/Ruleset split. These are
the code files that currently read, interpret, evaluate and present it.

**Generic reading (Core):**

- [`ContentPackReader`](../../src/modules/rulesets/Modules.Rulesets/Content/ContentPackReader.cs)
  no longer reads `description` directly: it loops the registered component
  readers over each raw Element and attaches matching components.
- [`ContentDescriptionComponentReader`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/Description/ContentDescriptionComponentReader.cs)
  is the description slice's reader: it claims the `description` field and
  parses it into a
  [`ContentDescriptionComponent`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/Description/ContentDescriptionComponent.cs).
- [`IContentElementComponentReader`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/IContentElementComponentReader.cs)
  and
  [`IContentElementComponent`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/IContentElementComponent.cs)
  are the generic contracts; additional component slices register through
  [`ContentElementComponentReaders`](../../src/modules/rulesets/Modules.Rulesets/Content/Components/ContentElementComponentReaders.cs)
  without replacing the fixed common fields.
- [`ContentElementDocument`](../../src/modules/rulesets/Modules.Rulesets/Content/ContentElementDocument.cs)
  carries the parsed components and exposes them through `GetComponent<T>()`.
- [`ContentPackDocument`](../../src/modules/rulesets/Modules.Rulesets/Content/ContentPackDocument.cs)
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

- [`DescriptionTests`](../../src/modules/rulesets/Modules.Rulesets.Tests/Content/DescriptionTests.cs)
  covers the description slice in isolation: parsing a demo pack string into
  a description component, the omitted case and the invalid-value case,
  without any Ruleset or module dependencies.
- [`ComponentRegistrationTests`](../../src/modules/rulesets/Modules.Rulesets.Tests/Content/ComponentRegistrationTests.cs)
  covers the extension seam: registering a test-only component reader
  without Core changes, envelope acceptance and rejection, reserved and
  duplicate field claims, and default host composition.
  New generic parsing tests belong in `Modules.Rulesets.Tests`.
- [`ContentLoadingTests`](../../src/modules/characters/Modules.Characters.Tests/Characters/ContentLoadingTests.cs)
  covers the generic reader: common metadata validation and retaining
  unknown declarations for the interpreter. These tests currently live in
  the Characters module tests; migrating them to
  `Modules.Rulesets.Tests` is part of the restructuring direction.
- [`ContentDeclarationTests`](../../src/modules/characters/Modules.Characters.Tests/Characters/ContentDeclarationTests.cs)
  covers D&D interpretation of authored fixtures, including Elements with
  descriptions and rejected invalid declarations.
- [`BuildEvaluationTests`](../../src/modules/characters/Modules.Characters.Tests/Characters/BuildEvaluationTests.cs)
  covers evaluation, including sheet values and `{{placeholder}}` resolution
  in sheet-facing text.

The restructuring observation is limited: Core owns description structure,
while DND5E5 retains Markdown/presentation interpretation and display.

## 3. Add a rule

This Statistic Rule is excerpted from the Fighter Element in the bundled pack.
It contributes the proficiency bonus to the Strength saving-throw statistic.

```json
{
  "id": "strength-save",
  "kind": "statistic",
  "target": {
    "subject": "character",
    "statistic": "strength.save"
  },
  "operation": "increase",
  "value": "strength.modifier + proficiency-bonus"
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
| `grant` | [GrantRuleDefinition](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/Grant/GrantRuleDefinition.cs) | [GrantRuleReader](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/Grant/GrantRuleReader.cs) | [GrantRuleTests](../../src/modules/rulesets/Modules.Rulesets.Tests/Content/Rules/Grant/GrantRuleTests.cs) |
| `selection` | [SelectionRuleDefinition](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/Selection/SelectionRuleDefinition.cs) | [SelectionRuleReader](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/Selection/SelectionRuleReader.cs) | [SelectionRuleTests](../../src/modules/rulesets/Modules.Rulesets.Tests/Content/Rules/Selection/SelectionRuleTests.cs) |
| `statistic` | [StatisticRuleDefinition](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/Statistic/StatisticRuleDefinition.cs) | [StatisticRuleReader](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/Statistic/StatisticRuleReader.cs) | [StatisticRuleTests](../../src/modules/rulesets/Modules.Rulesets.Tests/Content/Rules/Statistic/StatisticRuleTests.cs) |

- A Grant names an exact Element `target`; parsing does not resolve or
  apply that reference.
- A Selection's `options` is an expression with exactly one operator:
  `type`, a nonempty `ids` list, `tag`, nonempty `all` or `any` lists of
  expressions, or `not` with one expression. The existing `options.type`
  and `options.ids` forms remain valid; writing both in one object is invalid.
  Types, IDs and tags must be nonblank strings, and expression nesting is
  limited to a depth of 32 nodes. Matching uses ordinal, case-sensitive equality.
  Exact identity selectors retain their authored order and casing.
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

For example, the following synthetic Selection uses the shared reader and
matches either a subclass tagged `fighter` but not `excluded`, or the
explicitly identified Element:

```json
{
  "id": "subclass",
  "kind": "selection",
  "options": {
    "any": [
      {
        "all": [
          { "type": "subclass" },
          { "tag": "fighter" },
          { "not": { "tag": "excluded" } }
        ]
      },
      { "ids": [ "demo:feature:alternative" ] }
    ]
  }
}
```

For strict DND5E5 interpretation, the referenced Element must exist in the
pack and the Selection must match at least one Element.

An Element may declare `tags` as an array of nonblank author strings.
Omitted tags mean an empty list; duplicates do not affect matching. Tags
carry no inferred mechanics.

The DND5E5 [`ContentPack.PreviewSelection`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPack.cs)
method previews against one already interpreted pack, identifies its exact
ID and version, and returns matching Element IDs and names. It includes all
Sources in that pack, without Character Source filtering or eligibility
checks, and does not apply Elements. Every explicit ID is checked, including
inside negated and short-circuited branches; missing IDs make the preview
unsuccessful and are returned in `MissingIds`. This is not a Content Set or
dependency-resolution preview, and it does not imply full SRD coverage.

[`ContentRuleReaders`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/ContentRuleReaders.cs)
dispatches through registered
[`IContentRuleReader`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/IContentRuleReader.cs)
implementations and returns a
[`ContentRulesComponent`](../../src/modules/rulesets/Modules.Rulesets/Content/Rules/ContentRulesComponent.cs).
It rejects unsupported kinds and duplicate local Rule IDs. Extensions are
additive; they do not replace the built-in readers. The registration and
deferred-validation behavior is covered by
[`RuleRegistrationTests`](../../src/modules/rulesets/Modules.Rulesets.Tests/Content/Rules/RuleRegistrationTests.cs).

Common pack reading now attaches a `ContentRulesComponent`. Shared `grant`,
`selection` and `statistic` kinds are structurally parsed; an unknown kind is
retained as an unevaluated declaration so common loading does not silently
discard it. A strict interpreter rejects that declaration if it does not support
the kind. DND5E5 consumes the attached definitions and retains its existing
Selection count limit, `character` / `increase` Statistic restrictions,
numeric-expression grammar, armor condition and prerequisite interpretation.
Direct `ContentRuleReaders` extension remains additive. See
[`RuleInterpretationTests`](../../src/rulesets/Starlights.RuleSets.DND5E5.Tests/Content/Rules/RuleInterpretationTests.cs).
This extraction does not add new mechanics, Rule kinds, groups or
Requirement variants.

## 4. Add a requirement

This is the actual Requirement used by the bundled Defense fighting style's
Statistic Rule. The DND5E5 parser currently accepts this specific
`wearing-armor` condition for Statistic Rules.

```json
{
  "subject": "character",
  "fact": "wearing-armor",
  "is": true
}
```

This is not a general Requirement grammar. Although other Requirement shapes
exist in DND-owned declarations, adding a new shape requires parser support and
validation; a Statistic Rule cannot use an arbitrary condition.

Core attaches an Element-level Requirement as a cloned
`ContentRequirementComponent`. It validates only that the declaration is a
structured object. Core does not infer the meaning of `subject`, `fact`,
`is`, `atLeast`, progression or statistic/ability references. DND5E5 interprets
supported variants; feat prerequisite semantics remain inside the D&D-owned
feat definition.

## 5. Add a named, Ruleset-specific property

Properties carry structured content that is not itself a universal rule. The
property container is generic; the property's name, fields and interpretation
belong to a Ruleset.

The current registered named-object property is [`properties.spell`](#10-a-spell).
For DND5E5, other typed properties shown below are the parser's existing
array-shaped declarations; they are not examples of the newer named-object
contract.

Use a property for structured definition data accepted by a registered
property reader. Use a Rule for a supported contribution or decision.

## 6. Add sheet presentation

The bundled Second Wind Element demonstrates the parsed `sheet.values` and
`sheet.entries` fields. These values are presentation; the separate Statistic
Rule supplies the parsed numeric contribution.

```json
{
  "sheet": {
    "values": {
      "uses": "second-wind-uses"
    },
    "entries": [
      {
        "id": "second-wind",
        "description": "Bonus Action: regain 1d10 + Fighter level Hit Points.",
        "usage": "{{uses}} uses; regain one after a Short Rest and all after a Long Rest."
      }
    ]
  },
  "rules": [
    {
      "id": "uses",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "second-wind-uses"
      },
      "operation": "increase",
      "value": 2
    }
  ]
}
```

This is an excerpt from `srd521:feature:second-wind`. Core attaches the
ordered entry identities/text and cloned named values as
`ContentSheetComponent`; it does not assign meaning to a value or placeholder.
The DND5E5 interpreter accepts the currently supported numeric/text values,
validates placeholders and projects the runtime sheet entries.

An optional top-level `"sorting": <finite-number>` attaches a shared
`ContentSortingComponent`. It is semantic presentation order for options such
as ability scores or rarities, not Rule execution priority. Sorted candidates
come before unsorted candidates, equal numeric values use ordinal Element ID,
and unsorted candidates retain declaration order.

## 7. A weapon Element

A weapon is an `item` Element. The current weapon declarations are
Ruleset-specific array properties, not a generic `weapon-profile` contract.
See the actual [weapon-v2 declaration](#bounded-weapon-profile-weapon-v2)
below.
The profile describes a weapon use; it does not mean that a Character owns,
equips or attacks with the weapon.

## 8. A magic item

The current DND5E5 content parser has no magic-item property, structured
rarity field, or fire-resistance mechanic. A generic `grant` can link
Elements, but no parser-supported fire-resistance effect is defined in this
pack. Therefore this section has no JSON example: assigning a rarity or
resistance effect here would invent parser behavior.

## 9. A mundane item

A mundane item does not need a special “mundane” base class. The bundled
pack's Dungeoneer's Pack has no typed property:

```json
{
  "id": "srd521:item:dungeoneers-pack",
  "name": "Dungeoneer's Pack",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": []
}
```

The current parser does not accept a generic `equipment` property or weight
field. Items with supported structured data use the specific properties
documented in [Specialized item properties](#28-specialized-item-properties).

## 10. A spell

The DND5E5 parser test uses the following named property value. It is a
structural fixture, not a game spell:

```json
{
  "properties": {
    "spell": {
      "level": 1,
      "school": "evocation",
      "castingTime": "action",
      "range": "120 feet",
      "duration": "instantaneous",
      "components": {
        "verbal": true,
        "somatic": true,
        "material": "A small glass bead."
      },
      "ritual": true,
      "concentration": true
    }
  }
}
```

The object key identifies the property contract; no inner `kind` is needed.
Required fields are `level`, `school`, `castingTime`, `range`, and
`components.verbal` / `components.somatic`. Level is parsed as a nonnegative
integer; the other first-level fields are nonblank authored strings.
Optional fields are `duration`, `components.material` (nonblank material
description), `ritual`, and `concentration`. Omitted text stays absent;
omitted flags are false. Unknown fields and invalid types are errors.

This is the fixture from
[`SpellDefinitionTests`](../../src/rulesets/Starlights.RuleSets.DND5E5.Tests/Content/Spells/SpellDefinitionTests.cs).
It exercises a bounded definition-data slice, not complete D&D spell validation.
School labels and casting-time/range/duration strings are not converted into
mechanics. Material cost and consumption contracts, spell access, learning,
preparation, matching, sheet projection and casting are outside this slice.

### Spell definition slice

- [`SpellDefinitionComponent`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellDefinitionComponent.cs)
  carries the typed definition; its
  [`SpellComponents`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellComponents.cs)
  value contains verbal, somatic and material declarations.
- [`SpellDefinitionReader`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/Spells/SpellDefinitionReader.cs)
  owns parsing and structural validation of `properties.spell`.
- [`ContentPackInterpreter`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPackInterpreter.cs)
  registers that reader through the Ruleset-neutral
  [`IRulesetContentPropertyRegistration`](../../src/modules/rulesets/Modules.Rulesets/Content/IRulesetContentPropertyRegistration.cs)
  contract. Registering the DND5E5 interpreter makes its parser available
  automatically, only for that owner.
- [`ContentPackReader`](../../src/modules/rulesets/Modules.Rulesets/Content/ContentPackReader.cs)
  dispatches named property values through the selected owner's registry;
  Core has no spell-specific parsing.
- [`ContentPack`](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/ContentPack.cs)
  retains the parsed component in the interpreted Element and rejects spell
  properties attached to a non-spell Element.
- [`SpellDefinitionTests`](../../src/rulesets/Starlights.RuleSets.DND5E5.Tests/Content/Spells/SpellDefinitionTests.cs)
  loads demo JSON and checks only this slice: parsed spell data, absent and
  malformed declarations, owner isolation and interpretation.

Existing array-shaped properties are accepted only under their current
Ruleset, pack-version and Element-identity restrictions. Object-shaped
properties use registered names and reject unsupported keys during reading
rather than retaining them for later interpretation.

## 11. What belongs where

| Concern | Generic Element | Ruleset interpreter | Character |
| --- | --- | --- | --- |
| Stable Element identity | Yes | Validates supported identity rules | References it |
| Name, type and description | Yes | May impose Ruleset constraints | Displays it |
| Rule declaration and local identity | Carries it | Validates and evaluates it | Receives its effects |
| Element Requirement, sheet structure and sorting | Carries structure | Assigns supported meanings and validates references | Receives projected presentation |
| Typed property envelope | Carries it | Defines and interprets property kinds | Uses resulting capabilities |
| Class hit die | No universal meaning | Bounded `fighter-advancement` property | Stores resulting advancement facts |
| Weapon profile | No universal meaning | Version-gated `weapon` / `weapon-v2` properties | Owns possession and equipment state |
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

## 12. A feat Element

A feat is an Element whose content type distinguishes the kind of feat from
other reusable benefits. D&D feat categories, prerequisites and effects belong
to the Ruleset; the generic reader carries the Element identity and Rules.
This is the bundled Alert Element excerpt:

```json
{
  "id": "srd521:origin-feat:alert",
  "name": "Alert",
  "type": "origin-feat",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "feat-definition",
      "category": "origin",
      "repeatability": {
        "kind": "once"
      },
      "prerequisite": {
        "kind": "none"
      },
      "effects": []
    }
  ],
  "rules": [
    {
      "id": "initiative",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "initiative"
      },
      "operation": "increase",
      "value": "proficiency-bonus"
    }
  ]
}
```

The `feat-definition` property is gated to the F05 successor pack versions and
validates that the property category matches the Element type. The Statistic
Rule is the parsed Initiative contribution; this excerpt does not imply that
all feat effects are Rules or that a description executes an effect.

## 13. A class Element

A class is an Element, not a separate generic inheritance hierarchy. Its
progression data remains Ruleset-owned. The actual Fighter Element is in the
bundled [F05 1.3.0 pack](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/srd-5.2.1-f05-1.3.0.json).
It has ordinary Statistic, Selection and Grant Rules, plus the required
`fighter-advancement` property. The parser accepts that property only for the
exact F05 Fighter identity and validates the complete declaration; it does
not accept a generic `class-progression` property or the shortened class
examples previously shown here.

## 14. An ability Element

An ability is a content-defined Element that binds a display concept to
Ruleset-specific ability roles.

```json
{
  "id": "srd521:ability:strength",
  "name": "Strength",
  "type": "ability",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "ability": {
    "prefix": "strength",
    "modifier": "floor((strength.score - 10) / 2)"
  },
  "rules": []
}
```

The ability prefix connects the Element to supported input, modifier and
statistic roles. Display names do not determine that binding. A generic
Element does not infer ability names or D&D-specific suffixes.

The parser accepts optional `defaultInput` and `maximum` fields, but neither
is present in this bundled Ability declaration. Character input and its
fallback behavior are separate from this example.

## 15. A character Element

A Character Element is the content-defined root of a Character build. It Grants
supporting Elements and offers the initial decisions that the selected Ruleset
needs.

```json
{
  "id": "srd521:character:default",
  "name": "Dungeons & Dragons",
  "type": "character",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "standard-array",
      "values": [15, 14, 13, 12, 10, 8]
    }
  ],
  "rules": [
    {
      "id": "class",
      "kind": "selection",
      "options": {
        "type": "class"
      }
    },
    {
      "id": "species",
      "kind": "selection",
      "options": {
        "type": "species"
      }
    },
    {
      "id": "background",
      "kind": "selection",
      "options": {
        "type": "background"
      }
    }
  ]
}
```

Selecting this Element starts a build; it does not create or persist a
Character by itself. The Ruleset initializer establishes the root composition,
while Character-owned state records the player's Choices and build decisions.
A sole available Character Element may be selected automatically, but the
generic reader does not add available Elements or apply their Rules implicitly.

## 16. A species Element

A species is a content-defined Element. It can offer size, speed, skills,
feats or species features, but those meanings belong to the Ruleset.
This excerpt is the bundled Human Element, including its application-specific
hand-position policy:

```json
{
  "id": "srd521:species:human",
  "name": "Human",
  "type": "species",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "hand-positions",
      "policy": "reference-human",
      "positions": [
        {
          "id": "left",
          "label": "Left hand",
          "uses": ["wield"]
        },
        {
          "id": "right",
          "label": "Right hand",
          "uses": ["wield"]
        }
      ]
    }
  ],
  "sheet": {
    "entries": [
      {
        "id": "resourceful",
        "name": "Resourceful",
        "description": "Gain Heroic Inspiration after a Long Rest."
      }
    ]
  },
  "rules": [
    {
      "id": "size",
      "kind": "selection",
      "options": {
        "type": "size"
      }
    },
    {
      "id": "speed",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "speed"
      },
      "operation": "increase",
      "value": 30
    }
  ]
}
```

The parser's `hand-positions` property is restricted to this exact Human
Element in F05 weapon-successor packs. The declaration is application policy,
not an SRD species trait.

## 17. A subclass Element

A subclass is a content-defined Element whose advancement belongs to a class
entry. The current bounded Fighter example defines Champion as an Element:

```json
{
  "id": "srd521:subclass:champion",
  "name": "Champion",
  "type": "subclass",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": []
}
```

The parser currently stores Champion's threshold grants and choice inside the
Fighter's `fighter-advancement` property, not as ordinary level-gated Rules.
That property is bounded to this Fighter implementation. The serialized
class-level Requirement needed for an ordinary Rule representation is not
defined or accepted; do not copy a proposed level-gated Rule shape.

## 18. A background Element

A background combines ability choices, proficiencies, a feat and an equipment
decision. The Soldier excerpt shows the actual option type and referenced
Elements:

```json
{
  "id": "srd521:background:soldier",
  "name": "Soldier",
  "type": "background",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [
    {
      "id": "ability-increases",
      "kind": "selection",
      "options": {
        "type": "soldier-increases"
      }
    },
    {
      "id": "athletics",
      "kind": "grant",
      "target": "srd521:skill:athletics"
    },
    {
      "id": "intimidation",
      "kind": "grant",
      "target": "srd521:skill:intimidation"
    },
    {
      "id": "feat",
      "kind": "grant",
      "target": "srd521:origin-feat:savage-attacker"
    },
    {
      "id": "gaming-set",
      "kind": "selection",
      "options": {
        "ids": [
          "srd521:gaming-set:dice",
          "srd521:gaming-set:dragonchess",
          "srd521:gaming-set:playing-cards",
          "srd521:gaming-set:three-dragon-ante"
        ]
      }
    },
    {
      "id": "equipment",
      "kind": "selection",
      "options": {
        "type": "soldier-package"
      }
    }
  ]
}
```

The bundled DND5E5 content uses `soldier-increases` and `soldier-package`.
The parser does not impose a universal ability-increase or package category;
type labels alone do not add mechanics.

## 19. A size Element

The bundled Medium size Element is a plain typed Element:

```json
{
  "id": "srd521:size:medium",
  "name": "Medium",
  "type": "size",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": []
}
```

It has no size-specific Rule or parser contract. It is selected using an
ordinary Selection Rule; the Element's name does not create size mechanics.
The legacy Fighter migration classifier has a bounded conversion mapping for
size choices; it is not a general size interpreter.

## Saving throws

A saving throw is a Character statistic, not a separate generic Element type.
Granting a save through a class or feature uses an explicit Statistic Rule.

```json
{
  "id": "strength-save",
  "kind": "statistic",
  "target": {
    "subject": "character",
    "statistic": "strength.save"
  },
  "operation": "increase",
  "value": "strength.modifier + proficiency-bonus"
}
```

This is the Fighter's actual Rule excerpt. Its Statistic target and formula
are accepted by the DND5E5 interpreter; saving throws are not a separate
generic Rule kind.

## 20. A language Element

A language is a content-defined identity. It is usually granted directly or
offered as a Selection.

```json
{
  "id": "srd521:language:common",
  "name": "Common",
  "type": "language",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "sheet": {
    "entries": [
      {
        "id": "language",
        "name": "Common"
      }
    ]
  },
  "rules": []
}
```

## 21. A skill Element

A skill names a content fact and contributes that fact's proficiency modifier.

```json
{
  "id": "srd521:skill:athletics",
  "name": "Athletics",
  "type": "skill",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [
    {
      "id": "check",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "athletics"
      },
      "operation": "increase",
      "value": "proficiency-bonus"
    }
  ]
}
```

The skill name does not create the statistic. The target and value are
explicit; the content parser does not derive them from the display name.

## 22. A tool or gaming-set Element

Tools and gaming sets are content-defined proficiencies. The current D&D data
uses `tool` as the Element type for both. This actual gaming-set declaration
has an ID in the `gaming-set` namespace:

```json
{
  "id": "srd521:gaming-set:dice",
  "name": "Dice",
  "type": "tool",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "tool-proficiency"
    }
  ],
  "sheet": {
    "entries": [
      {
        "id": "tool",
        "name": "Dice proficiency"
      }
    ]
  },
  "rules": []
}
```

The `tool-proficiency` marker is accepted for `tool` Elements in F05
successor packs. It is not a generic proficiency mechanic.

## 23. A fighting-style Element

A fighting style is a content-defined option with normal Rules and optional
requirements. This is the bundled Defense Element excerpt:

```json
{
  "id": "srd521:fighting-style:defense",
  "name": "Defense",
  "type": "fighting-style",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "feat-definition",
      "category": "fighting-style",
      "repeatability": {
        "kind": "once"
      },
      "prerequisite": {
        "kind": "feature",
        "elementId": "srd521:feature:fighting-style"
      },
      "effects": []
    }
  ],
  "sheet": {
    "entries": [
      {
        "id": "defense",
        "description": "+1 Armor Class while wearing armor."
      }
    ]
  },
  "rules": [
    {
      "id": "armor",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "armor-class"
      },
      "operation": "increase",
      "value": 1,
      "requirement": {
        "subject": "character",
        "fact": "wearing-armor",
        "is": true
      }
    }
  ]
}
```

The feat property and Statistic Rule are both actual parser inputs. The
`wearing-armor` Requirement shown above is the bounded condition accepted for
this Statistic Rule.

## 24. A mastery Element

A mastery Element links a particular weapon to a mastery statistic.

```json
{
  "id": "srd521:mastery:greatsword",
  "name": "Greatsword — Graze",
  "type": "mastery",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "weapon-mastery",
      "weapon": "srd521:item:greatsword"
    }
  ],
  "rules": [
    {
      "id": "mastery",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "mastery.graze"
      },
      "operation": "increase",
      "value": 1
    }
  ]
}
```

The property verifies the weapon reference. The Rule records the D&D mastery
fact; possession, loading and attack execution remain separate Character facts.

## 25. Ability-increase choices

The Soldier background selects an Element of type `soldier-increases`. This is
the bundled Constitution +2, Dexterity +1 choice:

```json
{
  "id": "srd521:soldier-increases:con-dex",
  "name": "Constitution +2, Dexterity +1",
  "type": "soldier-increases",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [
    {
      "id": "constitution",
      "kind": "statistic",
      "target": {
        "subject": "character",
        "statistic": "constitution.score"
      },
      "operation": "increase",
      "value": 2
    },
    {
      "id": "dexterity",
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

`soldier-increases` is the current DND5E5 content type; `ability-increase` is
not a parser-supported replacement. Other choice types require their own
content contract and parser support.

## 26. An equipment package

The current parser has no generic package contract. The bundled Soldier
package uses the DND5E5-specific `soldier-package` type and the
`starting-package` property:

```json
{
  "id": "srd521:soldier-package:a",
  "name": "Soldier package A",
  "type": "soldier-package",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": [
    {
      "kind": "starting-package",
      "gold": 14,
      "items": [
        {
          "target": "srd521:item:spear",
          "quantity": 1
        },
        {
          "target": "srd521:item:shortbow",
          "quantity": 1
        },
        {
          "target": "srd521:item:arrows",
          "quantity": 20
        },
        {
          "targetSelection": "srd521:character:default/background/srd521:background:soldier/gaming-set",
          "quantity": 1
        },
        {
          "target": "srd521:item:healers-kit",
          "quantity": 1
        },
        {
          "target": "srd521:item:quiver",
          "quantity": 1
        },
        {
          "target": "srd521:item:travelers-clothes",
          "quantity": 1
        }
      ]
    }
  ]
}
```

The Fighter package uses the parallel `fighter-package` type.
`starting-package` accepts either an exact Element `target` or a
`targetSelection` plus a positive quantity. These DND5E5 declarations are not
a generic package contract; the content type and parser are Ruleset-specific.

## 27. Specialized feat properties

The D&D successor feat contract is currently named `feat-definition`.
It includes category, repeatability, a prerequisite tree and optional ability
and effect declarations.

```json
{
  "id": "srd521:origin-feat:skilled",
  "name": "Skilled",
  "type": "origin-feat",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "feat-definition",
      "category": "origin",
      "repeatability": {
        "kind": "repeatable"
      },
      "prerequisite": {
        "kind": "none"
      },
      "effects": [
        {
          "id": "proficiencies",
          "kind": "proficiency-choice",
          "count": 3,
          "types": ["skill", "tool"]
        }
      ]
    }
  ],
  "rules": []
}
```

Supported categories are `origin`, `general`, `fighting-style` and `epic-boon`.
Their Element types must match:

| Category | Element type |
| --- | --- |
| `origin` | `origin-feat` |
| `general` | `general-feat` |
| `fighting-style` | `fighting-style` |
| `epic-boon` | `epic-boon` |

Repeatability can be `once`, `repeatable`, or `different-choice` with a
`decisionId`. Prerequisites can use `none`, `character-level`, `feature`,
`ability-score`, `all`, or `any`. Typed effects are bounded D&D declarations
such as ranged attack bonuses, senses, proficiency choices, and Light-weapon
extra-damage rules.

This property is accepted only in the F05 successor pack versions and its
category must match the Element type. Parsing the typed effect declaration
does not by itself prove that an effect is applied during Character building.

## 28. Specialized item properties

Items remain Elements. The following are the actual property shapes currently
accepted by the DND5E5 parser; several have pack-version or identity gates.

### Armor

```json
{
  "id": "srd521:item:chain-mail",
  "name": "Chain Mail",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "armor",
      "armorClass": 16
    }
  ],
  "rules": []
}
```

### Legacy weapon

This is the legacy shape from the older
[F05 1.0.0 pack](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/srd-5.2.1-f05.json),
not a declaration accepted by F05 1.2.0 or 1.3.0:

```json
{
  "id": "srd521:item:greatsword",
  "name": "Greatsword",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "weapon",
      "ability": "strength",
      "damage": "2d6",
      "damageType": "slashing",
      "mastery": "Graze"
    }
  ],
  "rules": []
}
```

### Bounded weapon profile (`weapon-v2`)

```json
{
  "id": "srd521:item:javelin",
  "name": "Javelin",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "weapon-v2",
      "classification": "melee",
      "trainingCategory": "simple",
      "mastery": "Slow",
      "traits": [
        "thrown"
      ],
      "uses": [
        {
          "id": "melee",
          "label": "Melee",
          "mode": "melee",
          "delivery": "melee",
          "abilities": [
            "strength"
          ],
          "damage": "1d6",
          "damageType": "piercing",
          "hands": 1,
          "reachFeet": 5
        },
        {
          "id": "thrown",
          "label": "Thrown",
          "mode": "ranged",
          "delivery": "thrown",
          "abilities": [
            "strength"
          ],
          "damage": "1d6",
          "damageType": "piercing",
          "hands": 1,
          "rangeFeet": {
            "normal": 30,
            "long": 120
          }
        }
      ]
    }
  ],
  "rules": []
}
```

`weapon-v2` and `ammunition` are restricted to `item` Elements in F05
weapon-successor packs. The parser also validates referenced ability prefixes,
ammunition Elements, weapon profiles and mastery links.

### Ammunition and hand positions

```json
{
  "id": "srd521:item:arrows",
  "name": "Arrows",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "ammunition"
    }
  ],
  "rules": []
}
```

```json
{
  "id": "srd521:species:human",
  "name": "Human",
  "type": "species",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "properties": [
    {
      "kind": "hand-positions",
      "policy": "reference-human",
      "positions": [
        {
          "id": "left",
          "label": "Left hand",
          "uses": [
            "wield"
          ]
        },
        {
          "id": "right",
          "label": "Right hand",
          "uses": [
            "wield"
          ]
        }
      ]
    }
  ]
}
```

`armor` declares an Armor Class value. The legacy `weapon` shape is only
accepted in older pack versions; `weapon-v2` declares separate attack uses
and abilities but does not execute attacks. `ammunition` marks ammunition.
`hand-positions` is restricted to the exact Human identity and the `left` and
`right` IDs shown above; in this pack it is application policy, not an SRD
species trait.

## 29. Current Fighter advancement implementation

The current pinned Fighter content stores its bounded advancement in the
DND5E5-specific `fighter-advancement` property. The complete accepted
declaration is on the Fighter Element in the bundled
[F05 1.3.0 pack](../../src/rulesets/Starlights.RuleSets.DND5E5/Content/srd-5.2.1-f05-1.3.0.json);
it is intentionally not shortened here. The parser requires the complete
20-level Fighter progression and its subclass data, and accepts this property
only on the exact Fighter Element in the F05 pack. Empty `classLevels` and
`subclasses` arrays are not a valid example. This is current implementation,
not a generic progression contract or a proposed serialized Rule shape.

## 30. Standard ability generation

The Character Element's actual standard-array property is:

```json
{
  "properties": [
    {
      "kind": "standard-array",
      "values": [
        15,
        14,
        13,
        12,
        10,
        8
      ]
    }
  ]
}
```

This is an excerpt from `srd521:character:default` in the bundled pack.
`standard-array` describes one supported input method. It does not assign
scores or create Ability inputs. Point buy and rolled generation need separate
explicit contracts rather than extra fields inferred from the standard array.
