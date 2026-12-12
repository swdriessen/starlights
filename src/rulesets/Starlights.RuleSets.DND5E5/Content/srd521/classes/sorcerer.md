# Sorcerer

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 64–70). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:sorcerer` with `progression` and `weaponProficiency` (`simple`)
- Saving throw Proficiency Bonus on Constitution and Charisma
- Skill Proficiencies: Choose 2 from the Core Sorcerer Traits list
- `Hit Point Die` with `hitPointGain` (die 6, fixed 4)
- Subclass `srd521:subclass:draconic-sorcery` at level 3
- Features as sheet reminders / empty rules

### In Markdown
- Sorcerer Features table, Sorcery Points, cantrips, prepared spells, spell slots
- Armor Training: None
- Metamagic options
- Draconic Spells table

## Core Sorcerer Traits

Physical PDF page 64.

| Trait | Text |
| --- | --- |
| Primary Ability | Charisma |
| Hit Point Die | D6 per Sorcerer level |
| Saving Throw Proficiencies | Constitution and Charisma |
| Skill Proficiencies | Choose 2: Arcana, Deception, Insight, Intimidation, Persuasion, or Religion |
| Weapon Proficiencies | Simple weapons |
| Armor Training | None |
| Starting Equipment | Choose A or B: (A) Spear, 2 Daggers, Arcane Focus (crystal), Dungeoneer’s Pack, and 28 GP; or (B) 50 GP |

## Sorcerer Features

Physical PDF page 65.

| Level | Proficiency Bonus | Class Features | Sorcery Points | Cantrips | Prepared Spells | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | +2 | Spellcasting, Innate Sorcery | — | 4 | 2 | 2 | — | — | — | — | — | — | — | — |
| 2 | +2 | Font of Magic, Metamagic | 2 | 4 | 4 | 3 | — | — | — | — | — | — | — | — |
| 3 | +2 | Sorcerer Subclass | 3 | 4 | 6 | 4 | 2 | — | — | — | — | — | — | — |
| 4 | +2 | Ability Score Improvement | 4 | 5 | 7 | 4 | 3 | — | — | — | — | — | — | — |
| 5 | +3 | Sorcerous Restoration | 5 | 5 | 9 | 4 | 3 | 2 | — | — | — | — | — | — |
| 6 | +3 | Subclass feature | 6 | 5 | 10 | 4 | 3 | 3 | — | — | — | — | — | — |
| 7 | +3 | Sorcery Incarnate | 7 | 5 | 11 | 4 | 3 | 3 | 1 | — | — | — | — | — |
| 8 | +3 | Ability Score Improvement | 8 | 5 | 12 | 4 | 3 | 3 | 2 | — | — | — | — | — |
| 9 | +4 | — | 9 | 5 | 14 | 4 | 3 | 3 | 3 | 1 | — | — | — | — |
| 10 | +4 | Metamagic | 10 | 6 | 15 | 4 | 3 | 3 | 3 | 2 | — | — | — | — |
| 11 | +4 | — | 11 | 6 | 16 | 4 | 3 | 3 | 3 | 2 | 1 | — | — | — |
| 12 | +4 | Ability Score Improvement | 12 | 6 | 16 | 4 | 3 | 3 | 3 | 2 | 1 | — | — | — |
| 13 | +5 | — | 13 | 6 | 17 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | — | — |
| 14 | +5 | Subclass feature | 14 | 6 | 17 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | — | — |
| 15 | +5 | — | 15 | 6 | 18 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | — |
| 16 | +5 | Ability Score Improvement | 16 | 6 | 18 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | — |
| 17 | +6 | Metamagic | 17 | 6 | 19 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | 1 |
| 18 | +6 | Subclass feature | 18 | 6 | 20 | 4 | 3 | 3 | 3 | 3 | 1 | 1 | 1 | 1 |
| 19 | +6 | Epic Boon | 19 | 6 | 21 | 4 | 3 | 3 | 3 | 3 | 2 | 1 | 1 | 1 |
| 20 | +6 | Arcane Apotheosis | 20 | 6 | 22 | 4 | 3 | 3 | 3 | 3 | 2 | 2 | 1 | 1 |

### Font of Magic

> You can tap into the wellspring of magic within yourself. This wellspring is represented by Sorcery Points, which allow you to create a variety of magical effects.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:sorcerer-font-of-magic",
  "name": "Font of Magic",
  "rules": []
}
```

## Draconic Sorcery

Physical PDF pages 69–70. Breathe the Magic of Dragons

| Sorcerer Level | Spells |
| --- | --- |
| 3 | Alter Self, Chromatic Orb, Command, Dragon’s Breath |
| 5 | Fear, Fly |
| 7 | Arcane Eye, Charm Monster |
| 9 | Legend Lore, Summon Dragon |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Dimensional Travel is recommended.

