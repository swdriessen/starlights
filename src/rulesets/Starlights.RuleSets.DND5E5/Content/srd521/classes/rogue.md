# Rogue

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 61–64). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:rogue` with `progression` and `weaponProficiency` (`simple` only)
- Saving throw Proficiency Bonus on Dexterity and Intelligence
- Skill Proficiencies: Choose 4 from the Core Rogue Traits list
- `Hit Point Die` with `hitPointGain` (die 8, fixed 5)
- Weapon Mastery: two kinds
- Subclass `srd521:subclass:thief` at level 3
- Ability Score Improvement at 4, 8, 10, 12, 16, and 19
- Features as sheet reminders / empty rules

### In Markdown
- Rogue Features table and Sneak Attack dice
- Weapon Proficiencies: Simple weapons and Martial weapons that have the Finesse or Light property
- Armor Training: Light armor
- Tool Proficiencies: Thieves’ Tools

## Core Rogue Traits

Physical PDF page 61.

| Trait | Text |
| --- | --- |
| Primary Ability | Dexterity |
| Hit Point Die | D8 per Rogue level |
| Saving Throw Proficiencies | Dexterity and Intelligence |
| Skill Proficiencies | Choose 4: Acrobatics, Athletics, Deception, Insight, Intimidation, Investigation, Perception, Persuasion, Sleight of Hand, or Stealth |
| Weapon Proficiencies | Simple weapons and Martial weapons that have the Finesse or Light property |
| Tool Proficiencies | Thieves’ Tools |
| Armor Training | Light armor |
| Starting Equipment | Choose A or B: (A) Leather Armor, 2 Daggers, Shortsword, Shortbow, 20 Arrows, Quiver, Thieves’ Tools, Burglar’s Pack, and 8 GP; or (B) 100 GP |

## Rogue Features

Physical PDF page 62.

| Level | Proficiency Bonus | Class Features | Sneak Attack |
| --- | --- | --- | --- |
| 1 | +2 | Expertise, Sneak Attack, Thieves’ Cant, Weapon Mastery | 1d6 |
| 2 | +2 | Cunning Action | 1d6 |
| 3 | +2 | Rogue Subclass, Steady Aim | 2d6 |
| 4 | +2 | Ability Score Improvement | 2d6 |
| 5 | +3 | Cunning Strike, Uncanny Dodge | 3d6 |
| 6 | +3 | Expertise | 3d6 |
| 7 | +3 | Evasion, Reliable Talent | 4d6 |
| 8 | +3 | Ability Score Improvement | 4d6 |
| 9 | +4 | Subclass feature | 5d6 |
| 10 | +4 | Ability Score Improvement | 5d6 |
| 11 | +4 | Improved Cunning Strike | 6d6 |
| 12 | +4 | Ability Score Improvement | 6d6 |
| 13 | +5 | Subclass feature | 7d6 |
| 14 | +5 | Devious Strikes | 7d6 |
| 15 | +5 | Slippery Mind | 8d6 |
| 16 | +5 | Ability Score Improvement | 8d6 |
| 17 | +6 | Subclass feature | 9d6 |
| 18 | +6 | Elusive | 9d6 |
| 19 | +6 | Epic Boon | 10d6 |
| 20 | +6 | Stroke of Luck | 10d6 |

JSON `weaponProficiency` does not express Martial weapons that have the Finesse or Light property; only `simple` is declared.

### Sneak Attack

> The extra damage increases as you gain Rogue levels, as shown in the Sneak Attack column of the Rogue Features table.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:rogue-sneak-attack",
  "name": "Sneak Attack",
  "rules": []
}
```

## Thief

Physical PDF page 64. Hunt for Treasure as a Classic Adventurer

| Level | Feature |
| --- | --- |
| 3 | Fast Hands |
| 3 | Second-Story Work |
| 9 | Supreme Sneak |
| 13 | Use Magic Device |
| 17 | Thief’s Reflexes |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Night Spirit is recommended.

