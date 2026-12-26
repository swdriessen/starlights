# Epic Boon feats

Source: `assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`, physical PDF page 88. Extracted with pypdf.

Each Epic Boon Feat (Prerequisite: Level 19+), except Spell Recall: Epic Boon Feat (Prerequisite: Level 19+, Spellcasting Feature). Spellcasting Feature is not a `srd521` Element; JSON uses `character-level` minimum 19 only.

Modeled in [epic-boons.json](./epic-boons.json): Ability Score Increase (maximum 30); Boon of Truesight `sense` truesight 60 feet.

## Boon of Combat Prowess

**Peerless Aim.** When you miss with an attack roll, you can hit instead. Once you use this benefit, you can’t use it again until the start of your next turn.

## Boon of Dimensional Travel

**Blink Steps.** Immediately after you take the Attack action or the Magic action, you can teleport up to 30 feet to an unoccupied space you can see.

## Boon of Fate

**Improve Fate.** When you or another creature within 60 feet of you succeeds on or fails a D20 Test, you can roll 2d4 and apply the total rolled as a bonus or penalty to the d20 roll. Once you use this benefit, you can’t use it again until you roll Initiative or finish a Short or Long Rest.

## Boon of Irresistible Offense

**Overcome Defenses.** The Bludgeoning, Piercing, and Slashing damage you deal always ignores Resistance.

**Overwhelming Strike.** When you roll a 20 on the d20 for an attack roll, you can deal extra damage to the target equal to the ability score increased by this feat. The extra damage’s type is the same as the attack’s type.

## Boon of Spell Recall

**Free Casting.** Whenever you cast a spell with a level 1–4 spell slot, roll 1d4. If the number you roll is the same as the slot’s level, the slot isn’t expended.

## Boon of the Night Spirit

**Merge with Shadows.** While within Dim Light or Darkness, you can give yourself the Invisible condition as a Bonus Action. The condition ends on you immediately after you take an action, a Bonus Action, or a Reaction.

**Shadowy Form.** While within Dim Light or Darkness, you have Resistance to all damage except Psychic and Radiant.

Suggested JSON for unmodeled boon benefits (existing kinds only; keep `effects` empty except Truesight):

```json
{
  "kind": "feat-definition",
  "category": "epic-boon",
  "repeatability": {
    "kind": "once"
  },
  "prerequisite": {
    "kind": "character-level",
    "minimum": 19
  },
  "abilityIncrease": {
    "id": "ability-increase",
    "maximum": 30,
    "abilityIds": [
      "srd521:ability:strength",
      "srd521:ability:dexterity",
      "srd521:ability:constitution",
      "srd521:ability:intelligence",
      "srd521:ability:wisdom",
      "srd521:ability:charisma"
    ],
    "options": [
      {
        "count": 1,
        "amount": 1
      }
    ]
  },
  "benefitsComplete": false,
  "effects": []
}
```
