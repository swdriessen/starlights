# Fighter

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 47–49). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:fighter` (id kept) with `progression` and `weaponProficiency` (`simple`, `martial`)
- Saving throw Proficiency Bonus on Strength and Constitution
- Skill Proficiencies: Choose 2 from the Core Fighter Traits list
- `Hit Point Die` with `hitPointGain` (die 10, fixed 6)
- Fighting Style selection (`options.type` `fighting-style`; feat ids live in feats/ as `srd521:fighting-style:*`)
- Weapon Mastery counts 3 / 4 / 5 / 6 at levels 1 / 4 / 10 / 16
- Subclass `srd521:subclass:champion` at level 3
- Ability Score Improvement at 4, 6, 8, 12, 14, 16; Epic Boon selection includes Boon of Combat Prowess at 19
- Features as sheet reminders / empty rules (no Second Wind resource statistics)

### In Markdown
- Fighter Features table including Second Wind uses and Weapon Mastery
- Armor Training: Light, Medium, and Heavy armor and Shields
- Starting Equipment packages A, B, or C
- Action Surge, Indomitable, and Extra Attack use counts
- Full feature essays

## Core Fighter Traits

Physical PDF page 47.

| Trait | Text |
| --- | --- |
| Primary Ability | Strength or Dexterity |
| Hit Point Die | D10 per Fighter level |
| Saving Throw Proficiencies | Strength and Constitution |
| Skill Proficiencies | Choose 2: Acrobatics, Animal Handling, Athletics, History, Insight, Intimidation, Persuasion, Perception, or Survival |
| Weapon Proficiencies | Simple and Martial weapons |
| Armor Training | Light, Medium, and Heavy armor and Shields |
| Starting Equipment | Choose A, B, or C: (A) Chain Mail, Greatsword, Flail, 8 Javelins, Dungeoneer’s Pack, and 4 GP; (B) Studded Leather Armor, Scimitar, Short sword, Longbow, 20 Arrows, Quiver, Dungeoneer’s Pack, and 11 GP; or (C) 155 GP |

## Fighter Features

Physical PDF page 47.

| Level | Proficiency Bonus | Class Features | Second Wind | Weapon Mastery |
| --- | --- | --- | --- | --- |
| 1 | +2 | Fighting Style, Second Wind, Weapon Mastery | 2 | 3 |
| 2 | +2 | Action Surge (one use), Tactical Mind | 2 | 3 |
| 3 | +2 | Fighter Subclass | 2 | 3 |
| 4 | +2 | Ability Score Improvement | 3 | 4 |
| 5 | +3 | Extra Attack, Tactical Shift | 3 | 4 |
| 6 | +3 | Ability Score Improvement | 3 | 4 |
| 7 | +3 | Subclass feature | 3 | 4 |
| 8 | +3 | Ability Score Improvement | 3 | 4 |
| 9 | +4 | Indomitable (one use), Tactical Master | 3 | 4 |
| 10 | +4 | Subclass feature | 4 | 5 |
| 11 | +4 | Two Extra Attacks | 4 | 5 |
| 12 | +4 | Ability Score Improvement | 4 | 5 |
| 13 | +5 | Indomitable (two uses), Studied Attacks | 4 | 5 |
| 14 | +5 | Ability Score Improvement | 4 | 5 |
| 15 | +5 | Subclass feature | 4 | 5 |
| 16 | +5 | Ability Score Improvement | 4 | 6 |
| 17 | +6 | Action Surge (two uses), Indomitable (three uses) | 4 | 6 |
| 18 | +6 | Subclass feature | 4 | 6 |
| 19 | +6 | Epic Boon | 4 | 6 |
| 20 | +6 | Three Extra Attacks | 4 | 6 |

> You have honed your martial prowess and gain a Fighting Style feat of your choice (see “Feats”). Defense is recommended.

### Second Wind

> You have a limited well of physical and mental stamina that you can draw on. As a Bonus Action, you can use it to regain Hit Points equal to 1d10 plus your Fighter level.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:fighter-second-wind",
  "name": "Second Wind",
  "rules": []
}
```

## Armor Training

> Light, Medium, and Heavy armor and Shields

No registered named property expresses armor training.

## Champion

Physical PDF page 49. Pursue Physical Excellence in Combat

| Level | Feature |
| --- | --- |
| 3 | Improved Critical |
| 3 | Remarkable Athlete |
| 7 | Additional Fighting Style |
| 10 | Heroic Warrior |
| 15 | Superior Critical |
| 18 | Survivor |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Combat Prowess is recommended.

