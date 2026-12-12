# Character Creation

## Contents

- [SRD source](#srd-source)
- [What the SRD contains](#what-the-srd-contains)
- [Why it is not modeled yet](#why-it-is-not-modeled-yet)
- [Suggested starlights-content/1 JSON shape](#suggested-starlights-content1-json-shape)
- [Attribution](#attribution)

## SRD source

Physical PDF pages 19–27 of [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf). Contents page ranges (PDF pages 2–4): Playing the Game 5–18, Character Creation 19–27, Spells 104–175, Rules Glossary 176–191, Gameplay Toolbox 192–203, Magic Items 204–253, Monsters 254–end (this PDF ends at physical page 364).

## What the SRD contains

Contents (PDF pages 2–4):

- Character Creation
- Choose a Character Sheet
- Create Your Character
- Level Advancement
- Starting at Higher Levels
- Multiclassing
- Trinkets

Create Your Character steps (physical PDF page 19):

1. Choose a Class
2. Determine Origin
3. Determine Ability Scores
4. Choose an Alignment
5. Fill in Details

Headings:

- Choose a Character Sheet
- Create Your Character
- Step 1: Choose Class
- Step 2: Character Origin
- Step 3: Ability Scores
- Step 4: Alignment
- Step 5: Character Creation Details
- Level Advancement
- Gaining a Level
- Tiers of Play
- Starting at Higher Levels
- Multiclassing
- Trinkets

Physical PDF page 19: “You’ll record the main details of your character on a character sheet.”

Physical PDF page 20: “Choose a species for your character. The following species options are detailed in “Character Origins”: Dragonborn, Dwarf, Elf, Gnome, Goliath, Halfling, Human, Orc, and Tiefling.”

## Why it is not modeled yet

Character Creation procedure text is not an Element. Class, species, and background Elements in this pack do not register this chapter as a mechanic or Element type.

## Suggested `starlights-content/1` JSON shape

The `properties.characterCreation` object is a future contract. The current reader must not be treated as accepting it.

```json
{
  "id": "srd521:rules:character-creation",
  "name": "Character Creation",
  "type": "rules",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": {
    "characterCreation": {}
  }
}
```

## Attribution

Catalog notes in this folder use the SRD 5.2.1 CC BY 4.0 attribution in [manifest.json](../manifest.json):

> This work includes material from the System Reference Document 5.2.1 (“SRD 5.2.1”) by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.

