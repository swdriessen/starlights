# Orc

Source: SRD 5.2.1, physical PDF pages 83 and 86.

`orc.json` grants Medium and Speed 30 feet. The following SRD facts are not expressed there.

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

Size: Medium (about 6–7 feet tall)

## Age

Members of most species live for about 80 years, with exceptions noted in the text about the species in “Character Origins.” Regardless of life span, members of all species reach physical maturity at about the same age. Your character can be any age that isn’t beyond their species’ normal life span.

## Adrenaline Rush

Adrenaline Rush. You can take the Dash action as a Bonus Action. When you do so, you gain a number of Temporary Hit Points equal to your Proficiency Bonus. You can use this trait a number of times equal to your Proficiency Bonus, and you regain all expended uses when you finish a Short or Long Rest.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "adrenaline-rush",
        "name": "Adrenaline Rush",
        "description": "You can take the Dash action as a Bonus Action. When you do so, you gain a number of Temporary Hit Points equal to your Proficiency Bonus. You can use this trait a number of times equal to your Proficiency Bonus, and you regain all expended uses when you finish a Short or Long Rest."
      }
    ]
  }
}
```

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

## Relentless Endurance

Relentless Endurance. When you are reduced to 0 Hit Points but not killed outright, you can drop to 1 Hit Point instead. Once you use this trait, you can’t do so again until you finish a Long Rest.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "relentless-endurance",
        "name": "Relentless Endurance",
        "description": "When you are reduced to 0 Hit Points but not killed outright, you can drop to 1 Hit Point instead. Once you use this trait, you can’t do so again until you finish a Long Rest."
      }
    ]
  }
}
```
