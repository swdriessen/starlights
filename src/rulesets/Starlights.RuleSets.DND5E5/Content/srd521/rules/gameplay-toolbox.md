# Gameplay Toolbox

## Contents

- [SRD source](#srd-source)
- [What the SRD contains](#what-the-srd-contains)
- [Why it is not modeled yet](#why-it-is-not-modeled-yet)
- [Suggested starlights-content/1 JSON shape](#suggested-starlights-content1-json-shape)
- [Attribution](#attribution)

## SRD source

Physical PDF pages 192–203 of [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf). Contents page ranges (PDF pages 2–4): Playing the Game 5–18, Character Creation 19–27, Spells 104–175, Rules Glossary 176–191, Gameplay Toolbox 192–203, Magic Items 204–253, Monsters 254–end (this PDF ends at physical page 364).

## What the SRD contains

Contents (PDF pages 2–4):

- Gameplay Toolbox
- Travel Pace
- Creating a Background
- Curses and Magical Contagions
- Environmental Effects
- Fear and Mental Stress
- Poison
- Traps
- Combat Encounters

Headings (physical PDF pages 192–203):

- Travel Pace
- Good Roads
- Slower Travelers
- Extended Travel
- Special Movement
- Vehicles
- Creating a Background
- 1: Choose Abilities
- 2: Choose a Feat
- 3: Choose Skill Proficiencies
- 4: Choose a Tool Proficiency
- 5: Choose Equipment
- Curses and Magical Contagions
- Curses
- Magical Contagions
- Environmental Effects
- Deep Water
- Extreme Cold
- Extreme Heat
- Frigid Water
- Heavy Precipitation
- High Altitude
- Slippery Ice
- Strong Wind
- Thin Ice
- Fear and Mental Stress
- Fear Effects
- Mental Stress Effects
- Poison
- Purchasing Poison
- Harvesting Poison
- Sample Poisons
- Traps
- Parts of a Trap
- Example Traps
- Combat Encounters
- Combat Encounter Difficulty
- Troubleshooting

Sample Poisons (physical PDF pages 197–198): Assassin’s Blood (150 GP), Burnt Othur Fumes (500 GP), Crawler Mucus (200 GP), Essence of Ether (300 GP), Malice (250 GP), Midnight Tears (1,500 GP), Oil of Taggit (400 GP), Pale Tincture (250 GP), Purple Worm Poison (2,000 GP), Serpent Venom (200 GP), Spider’s Sting (200 GP), Torpor (600 GP), Truth Serum (150 GP), Wyvern Poison (1,200 GP).

Example Traps: Collapsing Roof, Falling Net, Fire-Casting Statue, Hidden Pit, Poisoned Darts, Poisoned Needle, Rolling Stone, Spiked Pit.

Example Contagions: Cackle Fever, Sewer Plague, Sight Rot.

## Why it is not modeled yet

Gameplay Toolbox procedures are not Character-builder Elements. There is no registered mechanic and no Element type for this chapter.

## Suggested `starlights-content/1` JSON shape

The `properties.gameplayToolbox` object is a future contract. The current reader must not be treated as accepting it.

```json
{
  "id": "srd521:rules:gameplay-toolbox",
  "name": "Gameplay Toolbox",
  "type": "rules",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": {
    "gameplayToolbox": {}
  }
}
```

## Attribution

Catalog notes in this folder use the SRD 5.2.1 CC BY 4.0 attribution in [manifest.json](../manifest.json):

> This work includes material from the System Reference Document 5.2.1 (“SRD 5.2.1”) by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.

