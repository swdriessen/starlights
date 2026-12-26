# Bard

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 31–35). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:bard` with `progression` and `weaponProficiency` (`simple`)
- Saving throw Proficiency Bonus on Dexterity and Charisma
- Skill Proficiencies: Choose any 3 skills
- `Hit Point Die` with `hitPointGain` (die 8, fixed 5)
- Subclass `srd521:subclass:college-of-lore` at level 3
- College of Lore Bonus Proficiencies: three skill selections
- Features as sheet reminders / empty rules

### In Markdown
- Bard Features table, Bardic Die, Prepared Spells, and Spell Slots per Spell Level
- Armor Training: Light armor
- Tool Proficiencies: Choose 3 Musical Instruments
- Spellcasting (Charisma)
- Full feature essays

## Core Bard Traits

Physical PDF page 31.

| Trait | Text |
| --- | --- |
| Primary Ability | Charisma |
| Hit Point Die | D8 per Bard level |
| Saving Throw Proficiencies | Dexterity and Charisma |
| Skill Proficiencies | Choose any 3 skills (see “Playing the Game”) |
| Weapon Proficiencies | Simple weapons |
| Tool Proficiencies | Choose 3 Musical Instruments (see “Equipment”) |
| Armor Training | Light armor |
| Starting Equipment | Choose A or B: (A) Leather Armor, 2 Daggers, Musical Instrument of your choice, Entertainer’s Pack, and 19 GP; or (B) 90 GP |

## Bard Features

Physical PDF page 31.

| Level | Proficiency Bonus | Class Features | Bardic Die | Cantrips | Prepared Spells | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | +2 | Bardic Inspiration, Spellcasting | D6 | 2 | 4 | 2 | — | — | — | — | — | — | — | — |
| 2 | +2 | Expertise, Jack of All Trades | D6 | 2 | 5 | 3 | — | — | — | — | — | — | — | — |
| 3 | +2 | Bard Subclass | D6 | 2 | 6 | 4 | 2 | — | — | — | — | — | — | — |
| 4 | +2 | Ability Score Improvement | D6 | 3 | 7 | 4 | 3 | — | — | — | — | — | — | — |
| 5 | +3 | Font of Inspiration | D8 | 3 | 9 | 4 | 3 | 2 | — | — | — | — | — | — |
| 6 | +3 | Subclass feature | D8 | 3 | 10 | 4 | 3 | 3 | — | — | — | — | — | — |
| 7 | +3 | Countercharm | D8 | 3 | 11 | 4 | 3 | 3 | 1 | — | — | — | — | — |
| 8 | +3 | Ability Score Improvement | D8 | 3 | 12 | 4 | 3 | 3 | 2 | — | — | — | — | — |
| 9 | +4 | Expertise | D8 | 3 | 14 | 4 | 3 | 3 | 3 | 1 | — | — | — | — |
| 10 | +4 | Magical Secrets | D10 | 4 | 15 | 4 | 3 | 3 | 3 | 2 | — | — | — | — |
| 11 | +4 | — | D10 | 4 | 16 | 4 | 3 | 3 | 3 | 2 | 1 | — | — | — |
| 12 | +4 | Ability Score Improvement | D10 | 4 | 16 | 4 | 3 | 3 | 3 | 2 | 1 | — | — | — |
| 13 | +5 | — | D10 | 4 | 17 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | — | — |
| 14 | +5 | Subclass feature | D10 | 4 | 17 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | — | — |
| 15 | +5 | — | D12 | 4 | 18 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | — |
| 16 | +5 | Ability Score Improvement | D12 | 4 | 18 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | — |
| 17 | +6 | — | D12 | 4 | 19 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | 1 |
| 18 | +6 | Superior Inspiration | D12 | 4 | 20 | 4 | 3 | 3 | 3 | 3 | 1 | 1 | 1 | 1 |
| 19 | +6 | Epic Boon | D12 | 4 | 21 | 4 | 3 | 3 | 3 | 3 | 2 | 1 | 1 | 1 |
| 20 | +6 | Words of Creation | D12 | 4 | 22 | 4 | 3 | 3 | 3 | 3 | 2 | 2 | 1 | 1 |

### Spell Slots

> The Bard Features table shows how many spell slots you have to cast your level 1+ spells. You regain all expended slots when you finish a Long Rest.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:bard-spellcasting",
  "name": "Spellcasting",
  "type": "feature",
  "rules": []
}
```

## Armor Training and tools

> Armor Training Light armor

> Tool Proficiencies Choose 3 Musical Instruments (see “Equipment”)

No registered named property expresses armor training or musical-instrument tool picks.

## College of Lore

Physical PDF page 35. Plumb the Depths of Magical Knowledge

| Level | Feature |
| --- | --- |
| 3 | Bonus Proficiencies |
| 3 | Cutting Words |
| 6 | Magical Discoveries |
| 14 | Peerless Skill |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Spell Recall is recommended.

