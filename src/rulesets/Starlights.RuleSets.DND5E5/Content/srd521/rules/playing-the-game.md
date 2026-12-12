# Playing the Game

## Contents

- [SRD source](#srd-source)
- [What the SRD contains](#what-the-srd-contains)
- [Why it is not modeled yet](#why-it-is-not-modeled-yet)
- [Suggested starlights-content/1 JSON shape](#suggested-starlights-content1-json-shape)
- [Attribution](#attribution)

## SRD source

Physical PDF pages 5–18 of [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf). Contents page ranges (PDF pages 2–4): Playing the Game 5–18, Character Creation 19–27, Spells 104–175, Rules Glossary 176–191, Gameplay Toolbox 192–203, Magic Items 204–253, Monsters 254–end (this PDF ends at physical page 364).

## What the SRD contains

Contents (PDF pages 2–4):

- Playing the Game
- Rhythm of Play
- The Six Abilities
- D20 Tests
- Ability Checks
- Saving Throws
- Attack Rolls
- Advantage/Disadvantage
- Proficiency
- Actions
- Bonus Actions
- Reactions
- Social Interaction
- Exploration
- Vision and Light
- Hiding
- Interacting with Objects
- Hazards
- Travel
- Combat
- The Order of Combat
- Movement and Position
- Making an Attack
- Ranged Attacks
- Melee Attacks
- Mounted Combat
- Underwater Combat
- Damage and Healing
- Hit Points
- Damage Rolls
- Critical Hits
- Saving Throws and Damage
- Damage Types
- Resistance and Vulnerability
- Immunity
- Healing
- Dropping to 0 Hit Points
- Temporary Hit Points

Physical PDF page 5: “The three main pillars of D&D play are social interaction, exploration, and combat.”

Physical PDF page 5: “When an exception and a general rule disagree, the exception wins.”

Physical PDF page 5: “Whenever you divide or multiply a number in the game, round down if you end up with a fraction, even if the fraction is one-half or greater.”

## Why it is not modeled yet

Playing the Game is rules text, not a Character-builder Element. There is no registered mechanic and no Element type for this chapter.

## Suggested `starlights-content/1` JSON shape

The `properties.playingTheGame` object is a future contract. The current reader must not be treated as accepting it.

```json
{
  "id": "srd521:rules:playing-the-game",
  "name": "Playing the Game",
  "type": "rules",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": {
    "playingTheGame": {}
  }
}
```

## Attribution

Catalog notes in this folder use the SRD 5.2.1 CC BY 4.0 attribution in [manifest.json](../manifest.json):

> This work includes material from the System Reference Document 5.2.1 (“SRD 5.2.1”) by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.

