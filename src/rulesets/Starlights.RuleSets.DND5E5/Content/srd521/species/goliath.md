# Goliath

Source: SRD 5.2.1, physical PDF pages 83 and 85–86.

`goliath.json` grants Medium and Speed 35 feet. The following SRD facts are not expressed there.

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

Size: Medium (about 7–8 feet tall)

## Age

Members of most species live for about 80 years, with exceptions noted in the text about the species in “Character Origins.” Regardless of life span, members of all species reach physical maturity at about the same age. Your character can be any age that isn’t beyond their species’ normal life span.

## Giant Ancestry

Giant Ancestry. You are descended from Giants. Choose one of the following benefits—a supernatural boon from your ancestry; you can use the chosen benefit a number of times equal to your Proficiency Bonus, and you regain all expended uses when you finish a Long Rest:

Cloud’s Jaunt (Cloud Giant). As a Bonus Action, you magically teleport up to 30 feet to an unoccupied space you can see.

Fire’s Burn (Fire Giant). When you hit a target with an attack roll and deal damage to it, you can also deal 1d10 Fire damage to that target.

Frost’s Chill (Frost Giant). When you hit a target with an attack roll and deal damage to it, you can also deal 1d6 Cold damage to that target and reduce its Speed by 10 feet until the start of your next turn.

Hill’s Tumble (Hill Giant). When you hit a Large or smaller creature with an attack roll and deal damage to it, you can give that target the Prone condition.

Stone’s Endurance (Stone Giant). When you take damage, you can take a Reaction to roll 1d12. Add your Constitution modifier to the number rolled and reduce the damage by that total.

Storm’s Thunder (Storm Giant). When you take damage from a creature within 60 feet of you, you can take a Reaction to deal 1d8 Thunder damage to that creature.

Suggested JSON:

```json
{
  "id": "giant-ancestry",
  "kind": "selection",
  "options": {
    "type": "giant-ancestry"
  }
}
```

## Large Form

Large Form. Starting at character level 5, you can change your size to Large as a Bonus Action if you’re in a big enough space. This transformation lasts for 10 minutes or until you end it (no action required). For that duration, you have Advantage on Strength checks, and your Speed increases by 10 feet. Once you use this trait, you can’t use it again until you finish a Long Rest.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "large-form",
        "name": "Large Form",
        "description": "Starting at character level 5, you can change your size to Large as a Bonus Action if you’re in a big enough space. This transformation lasts for 10 minutes or until you end it (no action required). For that duration, you have Advantage on Strength checks, and your Speed increases by 10 feet. Once you use this trait, you can’t use it again until you finish a Long Rest."
      }
    ]
  }
}
```

## Powerful Build

Powerful Build. You have Advantage on any ability check you make to end the Grappled condition. You also count as one size larger when determining your carrying capacity.

Suggested JSON:

```json
{
  "sheet": {
    "entries": [
      {
        "id": "powerful-build",
        "name": "Powerful Build",
        "description": "You have Advantage on any ability check you make to end the Grappled condition. You also count as one size larger when determining your carrying capacity."
      }
    ]
  }
}
```
