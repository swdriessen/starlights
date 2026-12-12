# Weapons

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical pages 89–91. The Weapons table is on physical page 91. Property and mastery definitions are on physical pages 89–90.

`weapon-v2` cannot express cost, weight, Loading, or the Lance parenthetical Two-Handed exception. Damage must match `^[1-9][0-9]?d(?:4|6|8|10|12)$`.

## Loading

Physical page 90:

> You can fire only one piece of ammunition from a Loading weapon when you use an action, a Bonus Action, or a Reaction to fire it, regardless of the number of attacks you can normally make.

Loading is not a `weapon-v2` trait. Weapons table (physical page 91) lists Loading on Light Crossbow, Blowgun, Hand Crossbow, Heavy Crossbow, Musket, and Pistol.

## Reach

Physical page 90:

> A Reach weapon adds 5 feet to your reach when you attack with it, as well as when determining your reach for Opportunity Attacks with it.

Reach is not a `weapon-v2` trait. Melee uses for Glaive, Halberd, Lance, Pike, and Whip use `reachFeet` 10.

## Lance

Weapons table (physical page 91): Heavy, Reach, Two-Handed (unless mounted).

Physical page 90:

> A Two-Handed weapon requires two hands when you attack with it.

`weapon-v2` cannot express Two-Handed (unless mounted). `srd521:item:lance` omits the `two-handed` trait.

## Blowgun

Weapons table (physical page 91): Blowgun 1 Piercing Ammunition (Range 25/100; Needle), Loading Vex 1 lb. 10 GP.

`1 Piercing` is not a `weapon-v2` damage value. Suggested JSON (invalid for the current parser because `"damage": "1"`):

```json
{
  "id": "srd521:item:blowgun",
  "name": "Blowgun",
  "type": "item",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": [],
  "properties": [
    {
      "kind": "weapon-v2",
      "classification": "ranged",
      "trainingCategory": "simple",
      "mastery": "Vex",
      "traits": ["ammunition"],
      "uses": [
        {
          "id": "ranged",
          "label": "Ranged",
          "mode": "ranged",
          "delivery": "ammunition",
          "abilities": ["dexterity"],
          "damage": "1",
          "damageType": "piercing",
          "hands": 1,
          "rangeFeet": { "normal": 25, "long": 100 },
          "ammunitionItemId": "srd521:item:needles"
        }
      ]
    },
    {
      "kind": "item-role",
      "role": "weapon"
    }
  ]
}
```

## Cost and weight

Weapons table, physical page 91. Current item properties do not model cost or weight.

| Name | Weight | Cost |
| --- | --- | --- |
| Club | 2 lb. | 1 SP |
| Dagger | 1 lb. | 2 GP |
| Greatclub | 10 lb. | 2 SP |
| Handaxe | 2 lb. | 5 GP |
| Javelin | 2 lb. | 5 SP |
| Light Hammer | 2 lb. | 2 GP |
| Mace | 4 lb. | 5 GP |
| Quarterstaff | 4 lb. | 2 SP |
| Sickle | 2 lb. | 1 GP |
| Spear | 3 lb. | 1 GP |
| Dart | 1/4 lb. | 5 CP |
| Light Crossbow | 5 lb. | 25 GP |
| Shortbow | 2 lb. | 25 GP |
| Sling | — | 1 SP |
| Battleaxe | 4 lb. | 10 GP |
| Flail | 2 lb. | 10 GP |
| Glaive | 6 lb. | 20 GP |
| Greataxe | 7 lb. | 30 GP |
| Greatsword | 6 lb. | 50 GP |
| Halberd | 6 lb. | 20 GP |
| Lance | 6 lb. | 10 GP |
| Longsword | 3 lb. | 15 GP |
| Maul | 10 lb. | 10 GP |
| Morningstar | 4 lb. | 15 GP |
| Pike | 18 lb. | 5 GP |
| Rapier | 2 lb. | 25 GP |
| Scimitar | 3 lb. | 25 GP |
| Shortsword | 2 lb. | 10 GP |
| Trident | 4 lb. | 5 GP |
| Warhammer | 5 lb. | 15 GP |
| War Pick | 2 lb. | 5 GP |
| Whip | 3 lb. | 2 GP |
| Blowgun | 1 lb. | 10 GP |
| Hand Crossbow | 3 lb. | 75 GP |
| Heavy Crossbow | 18 lb. | 50 GP |
| Longbow | 2 lb. | 50 GP |
| Musket | 10 lb. | 500 GP |
| Pistol | 3 lb. | 250 GP |
