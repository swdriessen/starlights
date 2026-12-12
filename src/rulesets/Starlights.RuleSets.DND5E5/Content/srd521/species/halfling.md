# Halfling

Source: SRD 5.2.1, physical PDF pages 83 and 86.

`halfling.json` grants Small and Speed 30 feet. The following SRD facts are not expressed there.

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

Size: Small (about 2–3 feet tall)

## Age

Members of most species live for about 80 years, with exceptions noted in the text about the species in “Character Origins.” Regardless of life span, members of all species reach physical maturity at about the same age. Your character can be any age that isn’t beyond their species’ normal life span.

## Brave

Brave. You have Advantage on saving throws you make to avoid or end the Frightened condition.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "brave",
        "name": "Brave",
        "description": "You have Advantage on saving throws you make to avoid or end the Frightened condition."
      }
    ]
  }
}
```

## Halfling Nimbleness

Halfling Nimbleness. You can move through the space of any creature that is a size larger than you, but you can’t stop in the same space.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "halfling-nimbleness",
        "name": "Halfling Nimbleness",
        "description": "You can move through the space of any creature that is a size larger than you, but you can’t stop in the same space."
      }
    ]
  }
}
```

## Luck

Luck. When you roll a 1 on the d20 of a D20 Test, you can reroll the die, and you must use the new roll.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "luck",
        "name": "Luck",
        "description": "When you roll a 1 on the d20 of a D20 Test, you can reroll the die, and you must use the new roll."
      }
    ]
  }
}
```

## Naturally Stealthy

Naturally Stealthy. You can take the Hide action even when you are obscured only by a creature that is at least one size larger than you.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "naturally-stealthy",
        "name": "Naturally Stealthy",
        "description": "You can take the Hide action even when you are obscured only by a creature that is at least one size larger than you."
      }
    ]
  }
}
```
