# Origin feats

Source: `assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`, physical PDF page 87. Extracted with pypdf.

Modeled in [origin.json](./origin.json): Alert initiative (`statistic` `initiative` + `proficiency-bonus`); Skilled `proficiency-choice` count 3, types `skill` and `tool`, `repeatable`.

## Alert

Sheet reminder only for:

**Initiative Swap.** Immediately after you roll Initiative, you can swap your Initiative with the Initiative of one willing ally in the same combat. You can’t make this swap if you or the ally has the Incapacitated condition.

No `feat-definition` effect kind. Keep `effects` empty. `benefitsComplete` false.

## Magic Initiate

JSON cannot express spell grants. Repeatable-by-spell-list is `repeatability.kind` `different-choice` with `decisionId` `spell-list`.

**Two Cantrips.** You learn two cantrips of your choice from the Cleric, Druid, or Wizard spell list. Intelligence, Wisdom, or Charisma is your spellcasting ability for this feat’s spells (choose when you select this feat).

**Level 1 Spell.** Choose a level 1 spell from the same list you selected for this feat’s cantrips. You always have that spell prepared. You can cast it once without a spell slot, and you regain the ability to cast it in that way when you finish a Long Rest. You can also cast the spell using any spell slots you have.

**Spell Change.** Whenever you gain a new level, you can replace one of the spells you chose for this feat with a different spell of the same level from the chosen spell list.

**Repeatable.** You can take this feat more than once, but you must choose a different spell list each time.

Suggested JSON (existing kinds only; spell grants omitted):

```json
{
  "kind": "feat-definition",
  "category": "origin",
  "repeatability": {
    "kind": "different-choice",
    "decisionId": "spell-list"
  },
  "prerequisite": {
    "kind": "none"
  },
  "benefitsComplete": false,
  "effects": []
}
```

## Savage Attacker

Sheet reminder only:

You’ve trained to deal particularly damaging strikes. Once per turn when you hit a target with a weapon, you can roll the weapon’s damage dice twice and use either roll against the target.

No `feat-definition` effect kind. Keep `effects` empty. `benefitsComplete` false.
