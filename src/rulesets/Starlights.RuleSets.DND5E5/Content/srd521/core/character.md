# Character

Physical PDF pages: 5, 9, 19–22 (`assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`). Extracted with pypdf.

`character.json` is the catalog Character Element. It grants the six abilities, the six saving throws, Common, skill and Passive Perception formulas, Initiative, and Standard Array values. It selects class, species, background, and two Standard languages other than Common.

## Expressed

Physical page 21:

> Standard Array. Use the following six scores for your abilities: 15, 14, 13, 12, 10, 8.

Physical page 22:

> Passive Perception = 10 + Wisdom (Perception) check modifier

> Initiative. Write your Dexterity modifier in the space for Initiative on your character sheet.

Physical page 9 Skills table ability mappings are used for the eighteen skill formulas.

## Not expressed

Physical page 21:

> Random Generation. Roll four d6s and record the total of the highest three dice. Do this five more times, so you have six numbers.

> Point Cost. You have 27 points to spend on your ability scores. The cost of each score is shown on the Ability Score Point Costs table.

Ability Score Point Costs (physical page 21): 8 costs 0; 9 costs 1; 10 costs 2; 11 costs 3; 12 costs 4; 13 costs 5; 14 costs 7; 15 costs 9.

Physical page 21:

> Choose your character’s alignment from the options below, and note it on your character sheet.

starlights-content/1 on this Character Element has no Random Generation, Point Cost, or alignment declarations.

## Suggested JSON

```json
{
  "kind": "point-cost",
  "points": 27,
  "costs": [
    { "score": 8, "cost": 0 },
    { "score": 9, "cost": 1 },
    { "score": 10, "cost": 2 },
    { "score": 11, "cost": 3 },
    { "score": 12, "cost": 4 },
    { "score": 13, "cost": 5 },
    { "score": 14, "cost": 7 },
    { "score": 15, "cost": 9 }
  ]
}
```
