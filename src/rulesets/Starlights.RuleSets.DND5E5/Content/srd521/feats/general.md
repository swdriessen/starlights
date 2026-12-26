# General feats

Source: `assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`, physical PDF page 87. Extracted with pypdf.

Modeled in [general.json](./general.json): Ability Score Improvement (`repeatable`, `character-level` 4, `abilityIncrease` +2 or two +1, maximum 20). Grappler `abilityIncrease` Strength or Dexterity +1, maximum 20, and prerequisite Level 4+, Strength or Dexterity 13+.

## Grappler

General Feat (Prerequisite: Level 4+, Strength or Dexterity 13+)

Modeled:

**Ability Score Increase.** Increase your Strength or Dexterity score by 1, to a maximum of 20.

Unsupported; sheet reminders; `benefitsComplete` false; `effects` empty:

**Punch and Grab.** When you hit a creature with an Unarmed Strike as part of the Attack action on your turn, you can use both the Damage and the Grapple option. You can use this benefit only once per turn.

**Attack Advantage.** You have Advantage on attack rolls against a creature Grappled by you.

**Fast Wrestler.** You don’t have to spend extra movement to move a creature Grappled by you if the creature is your size or smaller.

Suggested JSON (existing kinds only):

```json
{
  "kind": "feat-definition",
  "category": "general",
  "repeatability": {
    "kind": "once"
  },
  "prerequisite": {
    "kind": "all",
    "terms": [
      {
        "kind": "character-level",
        "minimum": 4
      },
      {
        "kind": "any",
        "terms": [
          {
            "kind": "ability-score",
            "elementId": "srd521:ability:strength",
            "minimum": 13
          },
          {
            "kind": "ability-score",
            "elementId": "srd521:ability:dexterity",
            "minimum": 13
          }
        ]
      }
    ]
  },
  "abilityIncrease": {
    "id": "ability-increase",
    "maximum": 20,
    "abilityIds": [
      "srd521:ability:strength",
      "srd521:ability:dexterity"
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
