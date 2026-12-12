# Monk

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 49–52). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:monk` with `progression` and `weaponProficiency` (`simple` only)
- Saving throw Proficiency Bonus on Strength and Dexterity
- Skill Proficiencies: Choose 2 from the Core Monk Traits list
- `Hit Point Die` with `hitPointGain` (die 8, fixed 5)
- Subclass `srd521:subclass:warrior-of-the-open-hand` at level 3
- Features as sheet reminders / empty rules

### In Markdown
- Monk Features table (Martial Arts, Focus Points, Unarmored Movement)
- Weapon Proficiencies: Simple weapons and Martial weapons that have the Light property
- Armor Training: None
- Tool Proficiencies: Choose one type of Artisan’s Tools or Musical Instrument
- Monk’s Focus (Flurry of Blows, Patient Defense, Step of the Wind)

## Core Monk Traits

Physical PDF page 49.

| Trait | Text |
| --- | --- |
| Primary Ability | Dexterity and Wisdom |
| Hit Point Die | D8 per Monk level |
| Saving Throw Proficiencies | Strength and Dexterity |
| Skill Proficiencies | Choose 2: Acrobatics, Athletics, History, Insight, Religion, or Stealth |
| Weapon Proficiencies | Simple weapons and Martial weapons that have the Light property |
| Tool Proficiencies | Choose one type of Artisan’s Tools or Musical Instrument (see “Equipment”) |
| Armor Training | None |
| Starting Equipment | Choose A or B: (A) Spear, 5 Daggers, Artisan’s Tools or Musical Instrument chosen for the tool proficiency above, Explorer’s Pack, and 11 GP; or (B) 50 GP |

## Monk Features

Physical PDF page 50.

| Level | Proficiency Bonus | Class Features | Martial Arts | Focus Points | Unarmored Movement |
| --- | --- | --- | --- | --- | --- |
| 1 | +2 | Martial Arts, Unarmored Defense | 1d6 | — | — |
| 2 | +2 | Monk’s Focus, Unarmored Movement, Uncanny Metabolism | 1d6 | 2 | +10 ft. |
| 3 | +2 | Deflect Attacks, Monk Subclass | 1d6 | 3 | +10 ft. |
| 4 | +2 | Ability Score Improvement, Slow Fall | 1d6 | 4 | +10 ft. |
| 5 | +3 | Extra Attack, Stunning Strike | 1d8 | 5 | +10 ft. |
| 6 | +3 | Empowered Strikes, Subclass feature | 1d8 | 6 | +15 ft. |
| 7 | +3 | Evasion | 1d8 | 7 | +15 ft. |
| 8 | +3 | Ability Score Improvement | 1d8 | 8 | +15 ft. |
| 9 | +4 | Acrobatic Movement | 1d8 | 9 | +15 ft. |
| 10 | +4 | Heightened Focus, Self-Restoration | 1d8 | 10 | +20 ft. |
| 11 | +4 | Subclass feature | 1d10 | 11 | +20 ft. |
| 12 | +4 | Ability Score Improvement | 1d10 | 12 | +20 ft. |
| 13 | +5 | Deflect Energy | 1d10 | 13 | +20 ft. |
| 14 | +5 | Disciplined Survivor | 1d10 | 14 | +25 ft. |
| 15 | +5 | Perfect Focus | 1d10 | 15 | +25 ft. |
| 16 | +5 | Ability Score Improvement | 1d10 | 16 | +25 ft. |
| 17 | +6 | Subclass feature | 1d12 | 17 | +25 ft. |
| 18 | +6 | Superior Defense | 1d12 | 18 | +30 ft. |
| 19 | +6 | Epic Boon | 1d12 | 19 | +30 ft. |
| 20 | +6 | Body and Mind | 1d12 | 20 | +30 ft. |

> Simple Melee weapons

> Martial Melee weapons that have the Light property

JSON `weaponProficiency` categories may be only `simple` or `martial`. Martial weapons that have the Light property are recorded here, not as a `martial` category grant.

### Monk’s Focus

> Your focus and martial training allow you to harness a well of extraordinary energy within yourself. This energy is represented by Focus Points.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:monk-monks-focus",
  "name": "Monk’s Focus",
  "rules": []
}
```

## Warrior of the Open Hand

Physical PDF page 52. Master Unarmed Combat Techniques

| Level | Feature |
| --- | --- |
| 3 | Open Hand Technique |
| 6 | Wholeness of Body |
| 11 | Fleet Step |
| 17 | Quivering Palm |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Irresistible Offense is recommended.

