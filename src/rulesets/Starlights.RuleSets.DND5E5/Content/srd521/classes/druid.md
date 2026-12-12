# Druid

Source: [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages 41–46). Extracted with pypdf. Line-break hyphenation was rejoined; words are otherwise unchanged.

JSON is a catalog fragment (`elements` only). Feature Elements are sheet reminders with empty `rules` unless noted. Sheet entries do not execute actions or resources.

## JSON versus Markdown

### In JSON
- Class `srd521:class:druid` with `progression` and `weaponProficiency` (`simple`)
- Saving throw Proficiency Bonus on Intelligence and Wisdom
- Skill Proficiencies: Choose 2 from the Core Druid Traits list
- `Hit Point Die` with `hitPointGain` (die 8, fixed 5)
- Subclass `srd521:subclass:circle-of-the-land` at level 3
- Features as sheet reminders / empty rules

### In Markdown
- Druid Features table, Wild Shape uses, cantrips, prepared spells, spell slots
- Armor Training: Light armor and Shields
- Tool Proficiencies: Herbalism Kit
- Circle of the Land Spells by land type

## Core Druid Traits

Physical PDF page 41.

| Trait | Text |
| --- | --- |
| Primary Ability | Wisdom |
| Hit Point Die | D8 per Druid level |
| Saving Throw Proficiencies | Intelligence and Wisdom |
| Skill Proficiencies | Choose 2: Animal Handling, Arcana, Insight, Medicine, Nature, Perception, Religion, or Survival |
| Weapon Proficiencies | Simple weapons |
| Tool Proficiencies | Herbalism Kit |
| Armor Training | Light armor and Shields |
| Starting Equipment | Choose A or B: (A) Leather Armor, Shield, Sickle, Druidic Focus (Quarterstaff), Explorer’s Pack, Herbalism Kit, and 9 GP; or (B) 50 GP |

## Druid Features

Physical PDF page 41.

| Level | Proficiency Bonus | Class Features | Wild Shape | Cantrips | Prepared Spells | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | +2 | Spellcasting, Druidic, Primal Order | — | 2 | 4 | 2 | — | — | — | — | — | — | — | — |
| 2 | +2 | Wild Shape, Wild Companion | 2 | 2 | 5 | 3 | — | — | — | — | — | — | — | — |
| 3 | +2 | Druid Subclass | 2 | 2 | 6 | 4 | 2 | — | — | — | — | — | — | — |
| 4 | +2 | Ability Score Improvement | 2 | 3 | 7 | 4 | 3 | — | — | — | — | — | — | — |
| 5 | +3 | Wild Resurgence | 2 | 3 | 9 | 4 | 3 | 2 | — | — | — | — | — | — |
| 6 | +3 | Subclass feature | 3 | 3 | 10 | 4 | 3 | 3 | — | — | — | — | — | — |
| 7 | +3 | Elemental Fury | 3 | 3 | 11 | 4 | 3 | 3 | 1 | — | — | — | — | — |
| 8 | +3 | Ability Score Improvement | 3 | 3 | 12 | 4 | 3 | 3 | 2 | — | — | — | — | — |
| 9 | +4 | — | 3 | 3 | 14 | 4 | 3 | 3 | 3 | 1 | — | — | — | — |
| 10 | +4 | Subclass feature | 3 | 4 | 15 | 4 | 3 | 3 | 3 | 2 | — | — | — | — |
| 11 | +4 | — | 3 | 4 | 16 | 4 | 3 | 3 | 3 | 2 | 1 | — | — | — |
| 12 | +4 | Ability Score Improvement | 3 | 4 | 16 | 4 | 3 | 3 | 3 | 2 | 1 | — | — | — |
| 13 | +5 | — | 3 | 4 | 17 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | — | — |
| 14 | +5 | Subclass feature | 3 | 4 | 17 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | — | — |
| 15 | +5 | Improved Elemental Fury | 3 | 4 | 18 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | — |
| 16 | +5 | Ability Score Improvement | 3 | 4 | 18 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | — |
| 17 | +6 | — | 4 | 4 | 19 | 4 | 3 | 3 | 3 | 2 | 1 | 1 | 1 | 1 |
| 18 | +6 | Beast Spells | 4 | 4 | 20 | 4 | 3 | 3 | 3 | 3 | 1 | 1 | 1 | 1 |
| 19 | +6 | Epic Boon | 4 | 4 | 21 | 4 | 3 | 3 | 3 | 3 | 2 | 1 | 1 | 1 |
| 20 | +6 | Archdruid | 4 | 4 | 22 | 4 | 3 | 3 | 3 | 3 | 2 | 2 | 1 | 1 |

### Wild Shape

> The power of nature allows you to assume the form of an animal.

Suggested JSON (not a registered property kind; catalog JSON keeps empty `rules`):

```json
{
  "id": "srd521:feature:druid-wild-shape",
  "name": "Wild Shape",
  "rules": []
}
```

## Armor Training

> Light armor and Shields

No registered named property expresses armor training or Herbalism Kit proficiency.

## Circle of the Land

Physical PDF page 46. Celebrate Connection to the Natural World

> Whenever you finish a Long Rest, choose one type of land: arid, polar, temperate, or tropical.

| Land | Druid Level 3 | 5 | 7 | 9 |
| --- | --- | --- | --- | --- |
| Arid Land | Blur, Burning Hands, Fire Bolt | Fireball | Blight | Wall of Stone |
| Polar Land | Fog Cloud, Hold Person, Ray of Frost | Sleet Storm | Ice Storm | Cone of Cold |
| Temperate Land | Misty Step, Shocking Grasp, Sleep | Lightning Bolt | Freedom of Movement | Tree Stride |
| Tropical Land | Acid Splash, Ray of Sickness, Web | Stinking Cloud | Polymorph | Insect Plague |

## Epic Boon

> You gain an Epic Boon feat (see “Feats”) or another feat of your choice for which you qualify. Boon of Dimensional Travel is recommended.

