# Magic Items

## Contents

- [SRD source](#srd-source)
- [What the SRD contains](#what-the-srd-contains)
- [Why it is not modeled yet](#why-it-is-not-modeled-yet)
- [Suggested starlights-content/1 JSON shape](#suggested-starlights-content1-json-shape)
- [Attribution](#attribution)

## SRD source

Physical PDF pages 204–253 of [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf). Contents page ranges (PDF pages 2–4): Playing the Game 5–18, Character Creation 19–27, Spells 104–175, Rules Glossary 176–191, Gameplay Toolbox 192–203, Magic Items 204–253, Monsters 254–end (this PDF ends at physical page 364).

## What the SRD contains

Contents (PDF pages 2–4):

- Magic Items
- Magic Item Categories
- Magic Item Rarity
- Activating a Magic Item
- “The Next Dawn”
- Cursed Items
- Magic Item Resilience
- Crafting Magic Items
- Sentient Magic Items
- Magic Items A–Z

Magic Item Categories table examples (physical PDF page 204):

| Category | Examples |
| --- | --- |
| Armor | +1 Leather Armor, +1 Shield |
| Potions | Potion of Healing |
| Rings | Ring of Invisibility |
| Rods | Immovable Rod |
| Scrolls | Spell Scroll |
| Staffs | Staff of Striking |
| Wands | Wand of Fireballs |
| Weapons | +1 Ammunition, +1 Longsword |
| Wondrous Items | Bag of Holding, Boots of Elvenkind |

Category headings on physical PDF pages 204–205: Armor, Potions, Rings, Rods, Scrolls, Staffs, Wands, Weapons, Wondrous Items.

Magic Item Rarities and Values (physical PDF page 206):

| Rarity | Value* |
| --- | --- |
| Common | 100 GP |
| Uncommon | 400 GP |
| Rare | 4,000 GP |
| Very Rare | 40,000 GP |
| Legendary | 200,000 GP |
| Artifact | Priceless |

> *Halve the value for a consumable item other than a Spell Scroll. The value of a Spell Scroll is double what it costs to scribe the scroll (as specified in the “Scribing Spell Scrolls” section of “Equipment”).

Physical PDF page 205: “Common magic items, such as a Potion of Healing, are the most plentiful. Artifacts, such as the Dragon Orb, are priceless, unique, and difficult to acquire.”

Magic Items A–Z begins on physical PDF page 209. This note does not list every item name.

## Why it is not modeled yet

DND5E5 has no registered magic-item property, rarity contract, or attunement mechanic on Elements. Mundane `item` Elements in this pack do not cover Magic Items A–Z. No Element type encodes Magic Item Categories.

## Suggested `starlights-content/1` JSON shape

The `properties.magic` object is a future contract. The current reader must not be treated as accepting it.

```json
{
  "id": "srd521:item:potion-of-healing",
  "name": "Potion of Healing",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": {
    "magic": {
      "category": "Potions",
      "rarity": "Common"
    }
  }
}
```

## Attribution

Catalog notes in this folder use the SRD 5.2.1 CC BY 4.0 attribution in [manifest.json](../manifest.json):

> This work includes material from the System Reference Document 5.2.1 (“SRD 5.2.1”) by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.

