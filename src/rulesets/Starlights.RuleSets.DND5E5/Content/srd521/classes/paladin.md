# Paladin

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 53–57). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:paladin` with `progression` and `weaponProficiency` (`simple`, `martial`)
- Saving throw Proficiency Bonus on Wisdom and Charisma
- Skill Proficiencies: Choose 2 from the Core Paladin Traits list
- `Hit Point Die` with `hitPointGain` (die 10, fixed 6)
- Weapon Mastery: two kinds
- Fighting Style selection at Paladin level 2 (`srd521:fighting-style:*` in feats/)
- Subclass `srd521:subclass:oath-of-devotion` at level 3
- Features as sheet reminders / empty rules

### In Markdown
- Paladin Features table, Channel Divinity, prepared spells, spell slots
- Armor Training: Light, Medium, and Heavy armor and Shields
- Lay On Hands pool
- Blessed Warrior option for Fighting Style
- Oath of Devotion spells

## Core Paladin Traits

Physical PDF page 53.

| Trait | Text |
| --- | --- |
| Primary Ability | Strength and Charisma |
| Hit Point Die | D10 per Paladin level |
| Saving Throw Proficiencies | Wisdom and Charisma |
| Skill Proficiencies | Choose 2: Athletics, Insight, Intimidation, Medicine, Persuasion, or Religion |
| Weapon Proficiencies | Simple and Martial weapons |
| Armor Training | Light, Medium, and Heavy armor and Shields |
| Starting Equipment | Choose A or B: (A) Chain Mail, Shield, Longsword, 6 Javelins, Holy Symbol, Priest’s Pack, and 9 GP; or (B) 150 GP |

## Paladin Features

Physical PDF page 53.

| Level | Proficiency Bonus | Class Features | Channel Divinity | Prepared Spells | 1 | 2 | 3 | 4 | 5 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | +2 | Lay On Hands, Spellcasting, Weapon Mastery | — | 2 | 2 | — | — | — | — |
| 2 | +2 | Fighting Style, Paladin’s Smite | — | 3 | 2 | — | — | — | — |
| 3 | +2 | Channel Divinity, Paladin Subclass | 2 | 4 | 3 | — | — | — | — |
| 4 | +2 | Ability Score Improvement | 2 | 5 | 3 | — | — | — | — |
| 5 | +3 | Extra Attack, Faithful Steed | 2 | 6 | 4 | 2 | — | — | — |
| 6 | +3 | Aura of Protection | 2 | 6 | 4 | 2 | — | — | — |
| 7 | +3 | Subclass feature | 2 | 7 | 4 | 3 | — | — | — |
| 8 | +3 | Ability Score Improvement | 2 | 7 | 4 | 3 | — | — | — |
| 9 | +4 | Abjure Foes | 2 | 9 | 4 | 3 | 2 | — | — |
| 10 | +4 | Aura of Courage | 2 | 9 | 4 | 3 | 2 | — | — |
| 11 | +4 | Radiant Strikes | 3 | 10 | 4 | 3 | 3 | — | — |
| 12 | +4 | Ability Score Improvement | 3 | 10 | 4 | 3 | 3 | — | — |
| 13 | +5 | — | 3 | 11 | 4 | 3 | 3 | 1 | — |
| 14 | +5 | Restoring Touch | 3 | 11 | 4 | 3 | 3 | 1 | — |
| 15 | +5 | Subclass feature | 3 | 12 | 4 | 3 | 3 | 2 | — |
| 16 | +5 | Ability Score Improvement | 3 | 12 | 4 | 3 | 3 | 2 | — |
| 17 | +6 | — | 3 | 14 | 4 | 3 | 3 | 3 | 1 |
| 18 | +6 | Aura Expansion | 3 | 14 | 4 | 3 | 3 | 3 | 1 |
| 19 | +6 | Epic Boon | 3 | 15 | 4 | 3 | 3 | 3 | 2 |
| 20 | +6 | Subclass feature | 3 | 15 | 4 | 3 | 3 | 3 | 2 |

> Your training with weapons allows you to use the mastery properties of two kinds of weapons of your choice with which you have proficiency, such as Longswords and Javelins.

> Instead of choosing one of those feats, you can choose the option below.

> Blessed Warrior. You learn two Cleric cantrips of your choice (see the Cleric class’s section for a list of Cleric spells).

## Armor Training

> Light, Medium, and Heavy armor and Shields

## Oath of Devotion

Physical PDF page 56. Uphold the Ideals of Justice and Order

| Level | Feature |
| --- | --- |
| 3 | Oath of Devotion Spells |
| 3 | Sacred Weapon |
| 7 | Aura of Devotion |
| 15 | Smite of Protection |
| 20 | Holy Nimbus |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Truesight is recommended.

