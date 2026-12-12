# Conditions

## Contents

- [SRD source](#srd-source)
- [What the SRD contains](#what-the-srd-contains)
- [Why it is not modeled yet](#why-it-is-not-modeled-yet)
- [Suggested starlights-content/1 JSON shape](#suggested-starlights-content1-json-shape)
- [Attribution](#attribution)

## SRD source

Physical PDF pages 176–191 of [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf). Contents page ranges (PDF pages 2–4): Playing the Game 5–18, Character Creation 19–27, Spells 104–175, Rules Glossary 176–191, Gameplay Toolbox 192–203, Magic Items 204–253, Monsters 254–end (this PDF ends at physical page 364).

## What the SRD contains

Condition names from Rules Glossary, Condition (physical PDF page 179):

- Blinded
- Charmed
- Deafened
- Exhaustion
- Frightened
- Grappled
- Incapacitated
- Invisible
- Paralyzed
- Petrified
- Poisoned
- Prone
- Restrained
- Stunned
- Unconscious

Headings tagged [Condition]:

- Blinded (physical PDF page 177; heading Blinded [Condition])
- Charmed (physical PDF page 178; heading Charmed [Condition])
- Deafened (physical PDF page 181; heading Deafened [Condition])
- Exhaustion (physical PDF page 181; heading Exhaustion [Condition])
- Frightened (physical PDF page 182; heading Frightened [Condition])
- Grappled (physical PDF page 182; heading Grappled [Condition])
- Incapacitated (physical PDF page 184; heading Incapacitated [Condition])
- Invisible (physical PDF page 184; heading Invisible [Condition])
- Paralyzed (physical PDF page 186; heading Paralyzed [Condition])
- Petrified (physical PDF page 186; heading Petrified [Condition])
- Poisoned (physical PDF page 186; heading Poisoned [Condition])
- Prone (physical PDF page 186; heading Prone [Condition])
- Restrained (physical PDF page 187; heading Restrained [Condition])
- Stunned (physical PDF page 189; heading Stunned [Condition])
- Unconscious (physical PDF page 191; heading Unconscious [Condition])

Physical PDF page 179: “A condition is a temporary game state. The definition of a condition says how it affects its recipient, and various rules define how to end a condition.”

Physical PDF page 179: “A condition doesn’t stack with itself; a recipient either has a condition or doesn’t. The Exhaustion condition is an exception to that rule.”

## Why it is not modeled yet

The `srd521` pack has no `condition` Element type and no registered condition mechanic. Glossary Condition text is not an Element.

## Suggested `starlights-content/1` JSON shape

Suggested type `condition` with empty `rules` and a `description`. The current reader must not be treated as accepting a condition mechanic. Blinded text is from physical PDF page 177.

```json
{
  "id": "srd521:condition:blinded",
  "name": "Blinded",
  "type": "condition",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "description": "While you have the Blinded condition, you experience the following effects.\n\nCan't See. You can't see and automatically fail any ability check that requires sight.\n\nAttacks Affected. Attack rolls against you have Advantage, and your attack rolls have Disadvantage.",
  "rules": []
}
```

## Attribution

Catalog notes in this folder use the SRD 5.2.1 CC BY 4.0 attribution in [manifest.json](../manifest.json):

> This work includes material from the System Reference Document 5.2.1 (“SRD 5.2.1”) by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.

