# Shields

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical page 92.

`item-role` allows only `inventory-only`, `weapon`, and `worn-armor`. A Shield is not worn armor and must not be authored as `worn-armor` with Armor Class 2.

`srd521:item:shield` is `inventory-only`. Physical page 92:

> You gain the Armor Class benefit of a Shield only if you have training with it.

> A creature can wear only one suit of armor at a time and wield only one Shield at a time.

Armor table (physical page 92): Shield (Utilize Action to Don or Doff); Armor Class (AC) +2; Weight 6 lb.; Cost 10 GP.

Suggested JSON for a future shield contract:

```json
{
  "id": "srd521:item:shield",
  "name": "Shield",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": [
    {
      "kind": "shield",
      "armorClassBonus": 2,
      "trainingRequired": true,
      "oneAtATime": true
    },
    {
      "kind": "item-role",
      "role": "shield"
    }
  ]
}
```

Armor Class (AC) +2.

> You gain the Armor Class benefit of a Shield only if you have training with it.

> A creature can wear only one suit of armor at a time and wield only one Shield at a time.
