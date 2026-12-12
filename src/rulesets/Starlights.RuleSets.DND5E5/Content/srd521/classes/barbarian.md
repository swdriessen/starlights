# Barbarian

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 28–30). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:barbarian` with named `progression` and `weaponProficiency` (`simple`, `martial`)
- Saving throw Proficiency Bonus on Strength and Constitution
- Skill Proficiencies: Choose 2 from the Core Barbarian Traits list
- `Hit Point Die` with `hitPointGain` (die 12, fixed 7)
- Proficiency Bonus +2 and increases at levels 5, 9, 13, 17
- Weapon Mastery counts 2 / 3 / 4 at levels 1 / 4 / 10
- Subclass `srd521:subclass:path-of-the-berserker` at level 3
- Class and subclass features as sheet reminders / empty rules

### In Markdown
- Barbarian Features table including Rages and Rage Damage
- Armor Training: Light and Medium armor and Shields
- Starting Equipment
- Rage rules (resistance, damage bonus, duration)
- Full feature essays

## Core Barbarian Traits

Physical PDF page 28.

| Trait | Text |
| --- | --- |
| Primary Ability | Strength |
| Hit Point Die | D12 per Barbarian level |
| Saving Throw Proficiencies | Strength and Constitution |
| Skill Proficiencies | Choose 2: Animal Handling, Athletics, Intimidation, Nature, Perception, or Survival |
| Weapon Proficiencies | Simple and Martial weapons |
| Armor Training | Light and Medium armor and Shields |
| Starting Equipment | Choose A or B: (A) Greataxe, 4 Handaxes, Explorer’s Pack, and 15 GP; or (B) 75 GP |

## Barbarian Features

Physical PDF page 28.

| Level | Proficiency Bonus | Class Features | Rages | Rage Damage | Weapon Mastery |
| --- | --- | --- | --- | --- | --- |
| 1 | +2 | Rage, Unarmored Defense, Weapon Mastery | 2 | +2 | 2 |
| 2 | +2 | Danger Sense, Reckless Attack | 2 | +2 | 2 |
| 3 | +2 | Barbarian Subclass, Primal Knowledge | 3 | +2 | 2 |
| 4 | +2 | Ability Score Improvement | 3 | +2 | 3 |
| 5 | +3 | Extra Attack, Fast Movement | 3 | +2 | 3 |
| 6 | +3 | Subclass feature | 4 | +2 | 3 |
| 7 | +3 | Feral Instinct, Instinctive Pounce | 4 | +2 | 3 |
| 8 | +3 | Ability Score Improvement | 4 | +2 | 3 |
| 9 | +4 | Brutal Strike | 4 | +3 | 3 |
| 10 | +4 | Subclass feature | 4 | +3 | 4 |
| 11 | +4 | Relentless Rage | 4 | +3 | 4 |
| 12 | +4 | Ability Score Improvement | 5 | +3 | 4 |
| 13 | +5 | Improved Brutal Strike | 5 | +3 | 4 |
| 14 | +5 | Subclass feature | 5 | +3 | 4 |
| 15 | +5 | Persistent Rage | 5 | +3 | 4 |
| 16 | +5 | Ability Score Improvement | 5 | +4 | 4 |
| 17 | +6 | Improved Brutal Strike | 6 | +4 | 4 |
| 18 | +6 | Indomitable Might | 6 | +4 | 4 |
| 19 | +6 | Epic Boon | 6 | +4 | 4 |
| 20 | +6 | Primal Champion | 6 | +4 | 4 |

### Rage

> You can imbue yourself with a primal power called Rage, a force that grants you extraordinary might and resilience.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:barbarian-rage",
  "name": "Rage",
  "sheet": {"entries": [{"id": "rages", "name": "Rages", "description": "You can enter your Rage the number of times shown for your Barbarian level in the Rages column of the Barbarian Features table."}]},
  "rules": []
}
```

## Armor Training

> Light and Medium armor and Shields

No registered named property expresses armor training. JSON `weaponProficiency` covers Simple and Martial weapons only.

## Path of the Berserker

Physical PDF page 30. Channel Rage into Violent Fury

| Level | Feature |
| --- | --- |
| 3 | Frenzy |
| 6 | Mindless Rage |
| 10 | Retaliation |
| 14 | Intimidating Presence |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Irresistible Offense is recommended.

