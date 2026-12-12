# Tiefling

Source: SRD 5.2.1, physical PDF pages 83 and 86.

`tiefling.json` models Size (Medium or Small) and Speed 30 feet. The following SRD facts are not expressed there.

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

Size: Medium (about 4–7 feet tall) or Small (about 3–4 feet tall), chosen when you select this species

## Age

Members of most species live for about 80 years, with exceptions noted in the text about the species in “Character Origins.” Regardless of life span, members of all species reach physical maturity at about the same age. Your character can be any age that isn’t beyond their species’ normal life span.

## Darkvision

Darkvision. You have Darkvision with a range of 60 feet.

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
  "value": 60
}
```

## Fiendish Legacy

Fiendish Legacy. You are the recipient of a legacy that grants you supernatural abilities. Choose a legacy from the Fiendish Legacies table. You gain the level 1 benefit of the chosen legacy. When you reach character levels 3 and 5, you learn a higher-level spell, as shown on the table. You always have that spell prepared. You can cast it once without a spell slot, and you regain the ability to cast it in that way when you finish a Long Rest. You can also cast the spell using any spell slots you have of the appropriate level. Intelligence, Wisdom, or Charisma is your spellcasting ability for the spells you cast with this trait (choose the ability when you select the legacy).

### Fiendish Legacies

| Legacy | Level 1 | Level 3 | Level 5 |
| --- | --- | --- | --- |
| Abyssal | You have Resistance to Poison damage. You also know the Poison Spray cantrip. | Ray of Sickness | Hold Person |
| Chthonic | You have Resistance to Necrotic damage. You also know the Chill Touch cantrip. | False Life | Ray of Enfeeblement |
| Infernal | You have Resistance to Fire damage. You also know the Fire Bolt cantrip. | Hellish Rebuke | Darkness |

Suggested JSON:

```json
{
  "id": "fiendish-legacy",
  "kind": "selection",
  "options": {
    "type": "fiendish-legacy"
  }
}
```

## Otherworldly Presence

Otherworldly Presence. You know the Thaumaturgy cantrip. When you cast it with this trait, the spell uses the same spellcasting ability you use for your Fiendish Legacy trait.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "otherworldly-presence",
        "name": "Otherworldly Presence",
        "description": "You know the Thaumaturgy cantrip. When you cast it with this trait, the spell uses the same spellcasting ability you use for your Fiendish Legacy trait."
      }
    ]
  }
}
```
