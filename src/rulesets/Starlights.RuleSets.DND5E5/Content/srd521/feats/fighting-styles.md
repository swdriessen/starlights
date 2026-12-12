# Fighting Style feats

Source: `assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`, physical PDF pages 87–88. Extracted with pypdf.

SRD Fighting Style feats: Archery, Defense, Great Weapon Fighting, Two-Weapon Fighting.

Each is a Fighting Style Feat (Prerequisite: Fighting Style Feature). `srd521` does not declare that feature Element; prerequisite is `none`.

Modeled in [fighting-styles.json](./fighting-styles.json): Archery `ranged-weapon-attack-bonus` value 2; Great Weapon Fighting `melee-two-hand-damage-die-minimum` rolledAtMost 2 treatedAs 3; Two-Weapon Fighting `light-weapon-extra-damage-ability-modifier`.

## Defense

Sheet reminder only. +1 Armor Class is not automated.

While you’re wearing Light, Medium, or Heavy armor, you gain a +1 bonus to Armor Class.

Suggested JSON (existing kinds only):

```json
{
  "kind": "feat-definition",
  "category": "fighting-style",
  "repeatability": {
    "kind": "once"
  },
  "prerequisite": {
    "kind": "none"
  },
  "benefitsComplete": false,
  "effects": []
}
```
