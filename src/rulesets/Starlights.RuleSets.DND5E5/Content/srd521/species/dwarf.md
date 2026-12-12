# Dwarf

Source: SRD 5.2.1, physical PDF pages 83–84.

`dwarf.json` grants Medium and Speed 30 feet. The following SRD facts are not expressed there.

## Creature Type

Creature Type: Humanoid

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "creature-type",
        "name": "Humanoid"
      }
    ]
  }
}
```

## Size

Size: Medium (about 4–5 feet tall)

## Age

Members of most species live for about 80 years, with exceptions noted in the text about the species in “Character Origins.” Regardless of life span, members of all species reach physical maturity at about the same age. Your character can be any age that isn’t beyond their species’ normal life span.

## Darkvision

Darkvision. You have Darkvision with a range of 120 feet.

Suggested JSON:

```json
{
  "id": "darkvision",
  "kind": "statistic",
  "target": {
    "subject": "character",
    "statistic": "darkvision"
  },
  "operation": "increase",
  "value": 120
}
```

## Dwarven Resilience

Dwarven Resilience. You have Resistance to Poison damage. You also have Advantage on saving throws you make to avoid or end the Poisoned condition.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "dwarven-resilience",
        "name": "Dwarven Resilience",
        "description": "You have Resistance to Poison damage. You also have Advantage on saving throws you make to avoid or end the Poisoned condition."
      }
    ]
  }
}
```

## Dwarven Toughness

Dwarven Toughness. Your Hit Point maximum increases by 1, and it increases by 1 again whenever you gain a level.

Suggested JSON:

```json
{
  "id": "dwarven-toughness",
  "kind": "statistic",
  "target": {
    "subject": "character",
    "statistic": "hit-points.maximum"
  },
  "operation": "increase",
  "value": "1 * level"
}
```

## Stonecunning

Stonecunning. As a Bonus Action, you gain Tremorsense with a range of 60 feet for 10 minutes. You must be on a stone surface or touching a stone surface to use this Tremorsense. The stone can be natural or worked. You can use this Bonus Action a number of times equal to your Proficiency Bonus, and you regain all expended uses when you finish a Long Rest.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "stonecunning",
        "name": "Stonecunning",
        "description": "As a Bonus Action, you gain Tremorsense with a range of 60 feet for 10 minutes. You must be on a stone surface or touching a stone surface to use this Tremorsense. The stone can be natural or worked. You can use this Bonus Action a number of times equal to your Proficiency Bonus, and you regain all expended uses when you finish a Long Rest."
      }
    ]
  }
}
```
